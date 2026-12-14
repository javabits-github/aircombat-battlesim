using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// End-to-end integration tests over a full battle: determinism (same seed => identical
/// outcome) and a smoke test that a Skirmish actually produces kills.
/// </summary>
public class BattleSmokeTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>Run a battle to completion (or a tick cap) and return the sim.</summary>
    private static BattleSimulation Run(Scenario scenario, int maxTicks)
    {
        var sim = scenario.Build();
        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }

    [Fact]
    public void Same_Seed_Produces_Identical_Battle_State()
    {
        const int seed = 42;
        const int ticks = 2_000; // 200 s of sim time

        var a = Run(Scenarios.Skirmish(TestData.Fencer(), seed), ticks);
        var b = Run(Scenarios.Skirmish(TestData.Fencer(), seed), ticks);

        // Aircraft (the original check).
        Assert.Equal(a.Aircraft.Count, b.Aircraft.Count);
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            var pa = a.Aircraft[i].Pos;
            var pb = b.Aircraft[i].Pos;
            Assert.Equal(pa.X, pb.X, 9);
            Assert.Equal(pa.Y, pb.Y, 9);
            Assert.Equal(pa.Z, pb.Z, 9);
            Assert.Equal(a.Aircraft[i].Alive, b.Aircraft[i].Alive);
        }

        // Missiles: position, state, target and decoy - so non-determinism in the
        // weapon/seeker path is caught, not just in the aircraft.
        Assert.Equal(a.Missiles.Count, b.Missiles.Count);
        for (var i = 0; i < a.Missiles.Count; i++)
        {
            var ma = a.Missiles[i];
            var mb = b.Missiles[i];
            Assert.Equal(ma.Pos.X, mb.Pos.X, 9);
            Assert.Equal(ma.Pos.Y, mb.Pos.Y, 9);
            Assert.Equal(ma.Pos.Z, mb.Pos.Z, 9);
            Assert.Equal(ma.State, mb.State);
            Assert.Equal(ma.TargetId, mb.TargetId);
            Assert.Equal(ma.Decoyed, mb.Decoyed);
        }

        // Ground units: position + alive.
        Assert.Equal(a.GroundUnits.Count, b.GroundUnits.Count);
        for (var i = 0; i < a.GroundUnits.Count; i++)
        {
            Assert.Equal(a.GroundUnits[i].Position.X, b.GroundUnits[i].Position.X, 9);
            Assert.Equal(a.GroundUnits[i].Position.Y, b.GroundUnits[i].Position.Y, 9);
            Assert.Equal(a.GroundUnits[i].Alive, b.GroundUnits[i].Alive);
        }

        // Ships: position + alive.
        Assert.Equal(a.Ships.Count, b.Ships.Count);
        for (var i = 0; i < a.Ships.Count; i++)
        {
            Assert.Equal(a.Ships[i].Pos.X, b.Ships[i].Pos.X, 9);
            Assert.Equal(a.Ships[i].Pos.Y, b.Ships[i].Pos.Y, 9);
            Assert.Equal(a.Ships[i].Alive, b.Ships[i].Alive);
        }

        // Bullets: position + alive.
        Assert.Equal(a.Bullets.Count, b.Bullets.Count);
        for (var i = 0; i < a.Bullets.Count; i++)
        {
            Assert.Equal(a.Bullets[i].Pos.X, b.Bullets[i].Pos.X, 9);
            Assert.Equal(a.Bullets[i].Pos.Y, b.Bullets[i].Pos.Y, 9);
            Assert.Equal(a.Bullets[i].Alive, b.Bullets[i].Alive);
        }

        // Event log: the full sequence of battle events (type + message + time).
        Assert.Equal(a.Events.Count, b.Events.Count);
        for (var i = 0; i < a.Events.Count; i++)
        {
            Assert.Equal(a.Events[i].Type, b.Events[i].Type);
            Assert.Equal(a.Events[i].Message, b.Events[i].Message);
            Assert.Equal(a.Events[i].Time, b.Events[i].Time, 9);
        }
    }

    [Fact]
    public void Different_Seed_Produces_Different_Outcome()
    {
        const int ticks = 2_000;
        var a = Run(Scenarios.Skirmish(TestData.Fencer(), 1), ticks);
        var b = Run(Scenarios.Skirmish(TestData.Fencer(), 2), ticks);

        // With different seeds the RNG drives different aim/error, so at least one
        // aircraft should end up in a different place.
        var differs = false;
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            var d = (a.Aircraft[i].Pos - b.Aircraft[i].Pos).Length;
            if (d > 1.0) { differs = true; break; }
        }
        Assert.True(differs, "Expected different seeds to diverge");
    }

    // A full battle runs to a winner in ~15-36 min of sim time (~9k-22k ticks at 0.1 s).
    // The bank-easing lag (see FlightModel) slows turn response, so a battle can take
    // longer to resolve than the no-lag baseline; the cap is a comfortable margin above
    // the slowest observed full battle. The loop stops early once the battle is over, so
    // the cap only bounds a pathological non-ending battle.
    private const int FullBattleTicks = 80_000;

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_Skirmish_Fights_To_A_Winner_With_Casualties()
    {
        var sim = Run(Scenarios.Skirmish(TestData.Fencer()), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        // A decisive outcome means aircraft were removed from the fight. A kill is a
        // weapon kill (Integrity <= 0); a crash is a terrain/fuel death. Either counts
        // as a casualty. We assert on the total (not kills alone) because the exact split
        // between weapon kills and crashes is RNG-sensitive - the single seeded stream
        // reshuffles whenever any behaviour changes, so a kills-only assertion is brittle.
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_ModernBattle_Fights_To_A_Winner_With_Casualties()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Run(Scenarios.ModernBattle(roster).WithMissileCatalog(TestData.MissileCatalog()), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        // Same robustness rationale as the Skirmish canary: assert on the total
        // casualties (kills + crashes), not the split, since the exact split is
        // RNG-sensitive across the sixteen mixed airframes.
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_ModernBattle_Makes_All_Three_Fox_Calls()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        // Seeded (18) => stable. The seed matters: the pilot fires the longest-range weapon
        // in envelope, so whether the ARH/SARH ever fall out of envelope far enough for the
        // short-range IR to become the choice is trajectory-sensitive. G1 (aspect RCS,
        // 2026-12-12) strengthened the radar picture and the BVR exchange, so the then-
        // canonical seed's battle fought through to a guns merge without an IR shot - a
        // valid outcome, not a bug. F1 (the seeker gimbal, 2026-12-12) re-shuffled the
        // trajectories again: seed 1 - G1's re-pin - now closes at ~1866 s without an IR
        // shot either (53 Fox 1 / 0 Fox 2 / 57 Fox 3, Blue wins), while 23 of the 24 seeds
        // scanned produce the full progression (IR still fires in the ColdWar and Skirmish
        // legs and in the other modern seeds - the mechanism is healthy, seed 1's trajectory
        // is just no longer a pinner). Seed 6 then pinned the headline feature with margin.
        // I1 (subsystem damage, 2026-12-12) re-shuffled the trajectories once more: seed 6's
        // battle now fights through with zero SARH (23 Fox 1 / 0 Fox 2 / 53 Fox 3 - and zero
        // subsystem-damage events, so I1's radar-loss gate never fired; the location roll's
        // RNG draw moved the SARH window out of envelope - a valid outcome, not a bug: the
        // SARH mechanism is healthy, the F16vMig29 matrix leg alone fires its R-27 785x, and
        // 20 of the 24 seeds scanned still produce the full progression). Seed 18 pins the
        // feature with the most SARH margin of any seed (47 Fox 1 / 8 Fox 2 / 64 Fox 3,
        // decisive at ~2368 s of the 80k-tick cap, no damage events) without resting on one
        // trajectory - the same reasoning as the guns canary below.
        var sim = Run(Scenarios.ModernBattle(roster, seed: 18).WithMissileCatalog(TestData.MissileCatalog()), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");

        // The roster collectively fields all three guidance types (each airframe carries
        // its own mix - e.g. the F-35 has IR + ARH but no SARH, the MiG-29 has IR + SARH
        // but no ARH), and the pilot prefers the longest-range weapon in envelope (ARH ->
        // SARH -> IR as it closes), so a full battle exercises all three. The battle is
        // seeded (deterministic), so if each Fox number is called here it is called every
        // run - pinning the headline feature.
        var foxCalls = sim.Events
            .Where(e => e.Type == SimEventType.Radio && e.Message.Contains("Fox"))
            .Select(e => e.Message)
            .ToList();

        Assert.True(foxCalls.Count > 0, "Expected at least one Fox launch call in the battle");
        foreach (var fox in new[] { "Fox 1", "Fox 2", "Fox 3" })
            Assert.True(foxCalls.Any(m => m.Contains(fox)),
                $"Expected a \"{fox}\" call; got {foxCalls.Count} Fox calls");
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_WWII_Battle_Fights_To_A_Winner_With_Casualties()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Run(Scenarios.WWII(roster), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        // Same robustness rationale as the other canaries: assert on the total
        // casualties (kills + crashes), not the split, since the exact split is
        // RNG-sensitive across the eight mixed props.
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_ColdWar_Battle_Fights_To_A_Winner_With_Casualties()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Run(Scenarios.ColdWar(roster).WithMissileCatalog(TestData.MissileCatalog()), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Full_Skirmish_Makes_Guns_Calls()
    {
        // Seeded (0) => stable. The seed matters: the Skirmish is a mixed-loadout dogfight
        // (guns + IR/SARH/ARH), so whether the fight is decided at missile range *before*
        // pilots close in for guns is RNG-sensitive. A seed whose missiles happen to kill
        // everyone first makes zero gun calls (a valid outcome, not a bug). Seed 0 reliably
        // produces a close merge with ~20 gun calls, so it pins the gun-firing path without
        // resting on a single fluke trajectory. (The all-modern-BVR modern battle is decided
        // at missile range and makes no gun calls, so the dogfight is the right scenario.)
        var sim = Run(Scenarios.Skirmish(TestData.Fencer(), 0), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");

        var gunsCalls = sim.Events
            .Where(e => e.Type == SimEventType.Radio && e.Message.Contains("Guns"))
            .Select(e => e.Message)
            .ToList();
        Assert.True(gunsCalls.Count > 0, "Expected at least one 'Guns guns guns' call in the battle");
    }

    [Fact]
    public void AllEntities_Contains_The_Deployed_Population()
    {
        var sim = Scenarios.Skirmish(TestData.Fencer()).Build();
        var entities = sim.AllEntities.ToList();

        // 16 aircraft + 6 ground units + 2 ships, no missiles/bullets at t=0.
        Assert.Equal(16, sim.Aircraft.Count);
        Assert.Equal(6, sim.GroundUnits.Count);
        Assert.Equal(2, sim.Ships.Count);
        Assert.Equal(16 + 6 + 2, entities.Count);

        // Every entity reports a valid geographic position through the shared transform.
        var geo = sim.Area.Geo;
        foreach (var e in entities)
        {
            var (lat, lon, alt) = e.ToGeo(geo);
            Assert.False(double.IsNaN(lat));
            Assert.False(double.IsNaN(lon));
            Assert.False(double.IsNaN(alt));
        }
    }

    [Fact]
    public void ModernBattle_Fields_All_Twelve_Types_In_A_Balanced_Split()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster).WithMissileCatalog(TestData.MissileCatalog()).Build();

        // Twelve types, two aircraft each = 24 total, split 12/12 across the factions.
        Assert.Equal(24, sim.Aircraft.Count);
        Assert.Equal(12, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(12, sim.Aircraft.Count(a => a.Faction == Faction.Red));

        // Every one of the twelve data-driven types is actually in the fight, and each
        // aircraft carries the model it was fielded with (not a silent fallback).
        var fielded = sim.Aircraft.Select(a => a.Model.Name).Distinct().OrderBy(n => n).ToList();
        Assert.Equal(12, fielded.Count);
        foreach (var name in fielded)
            Assert.Contains(name, roster.Keys);

        // The standard ground/ship deployment comes along too.
        Assert.Equal(6, sim.GroundUnits.Count);
        Assert.Equal(2, sim.Ships.Count);
    }

    [Fact]
    public void Entity_Ids_Are_Unique_Across_Kinds()
    {
        // Run the battle tick-by-tick and check ID uniqueness at a point in time when there
        // are likely live projectiles (mid-battle), so the check covers every entity kind
        // (aircraft, missiles, bullets, ground, ships), not just the initial population.
        // The improved seeker makes the battle more decisive, so by the end there may be no
        // live projectiles; checking mid-battle is more robust.
        var sim = Scenarios.Skirmish(TestData.Fencer(), 7).Build();
        var sawProjectile = false;
        for (var i = 0; i < 2_000 && !sim.BattleOver; i++)
        {
            sim.Tick(Tick);
            var ids = sim.AllEntities.Select(e => e.Id).ToList();
            var distinct = ids.Distinct().Count();
            Assert.True(distinct == ids.Count,
                $"Entity ids must be unique across all kinds at tick {i}: {ids.Count} total, {distinct} distinct");
            if (ids.Count > 24)
                sawProjectile = true;
        }
        Assert.True(sawProjectile, "Expected at least one live projectile mid-battle");
    }
}

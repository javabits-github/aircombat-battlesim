using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// End-to-end integration tests over a full battle: determinism (same seed ⇒ identical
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
    public void Same_Seed_Produces_Identical_Aircraft_Positions()
    {
        const int seed = 42;
        const int ticks = 2_000; // 200 s of sim time

        var a = Run(Scenarios.Skirmish(seed), ticks);
        var b = Run(Scenarios.Skirmish(seed), ticks);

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
    }

    [Fact]
    public void Different_Seed_Produces_Different_Outcome()
    {
        const int ticks = 2_000;
        var a = Run(Scenarios.Skirmish(1), ticks);
        var b = Run(Scenarios.Skirmish(2), ticks);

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

    // A full battle runs to a winner in ~15–36 min of sim time (≈9k–22k ticks at 0.1 s).
    // The cap is a comfortable margin above that; the loop stops early once the battle
    // is over, so the cap only bounds a pathological non-ending battle.
    private const int FullBattleTicks = 60_000;

    [Fact]
    public void Full_Skirmish_Fights_To_A_Winner_With_Casualties()
    {
        var sim = Run(Scenarios.Skirmish(), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        // A decisive outcome means aircraft were removed from the fight. A kill is a
        // weapon kill (Integrity <= 0); a crash is a terrain/fuel death. Either counts
        // as a casualty. We assert on the total (not kills alone) because the exact split
        // between weapon kills and crashes is RNG-sensitive — the single seeded stream
        // reshuffles whenever any behaviour changes, so a kills-only assertion is brittle.
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    public void Full_ModernBattle_Fights_To_A_Winner_With_Casualties()
    {
        var roster = AircraftModelLoader.LoadDirectory(AircraftDataDir());
        var sim = Run(Scenarios.ModernBattle(roster), FullBattleTicks);

        Assert.True(sim.BattleOver, "Battle should have ended within the tick cap");
        Assert.NotNull(sim.Result);

        // Same robustness rationale as the Skirmish canary: assert on the total
        // casualties (kills + crashes), not the split, since the exact split is
        // RNG-sensitive across the eight mixed airframes.
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        Assert.True(kills + crashes >= 1,
            $"Expected at least one casualty (kill or crash), got {kills} kills / {crashes} crashes");
    }

    [Fact]
    public void AllEntities_Contains_The_Deployed_Population()
    {
        var sim = Scenarios.Skirmish().Build();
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

    /// <summary>
    /// Locate the repo's <c>data/aircraft</c> directory by walking up from the test
    /// output directory (mirrors <see cref="JsonLoadingTests"/>).
    /// </summary>
    private static string AircraftDataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = new DirectoryInfo(Path.Combine(dir.FullName, "data", "aircraft"));
            if (candidate.Exists) return candidate.FullName;
        }
        throw new DirectoryNotFoundException($"Could not locate data/aircraft from {AppContext.BaseDirectory}");
    }

    [Fact]
    public void ModernBattle_Fields_All_Eight_Types_In_A_Balanced_Split()
    {
        var roster = AircraftModelLoader.LoadDirectory(AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster).Build();

        // Eight types, two aircraft each = 16 total, split 8/8 across the factions.
        Assert.Equal(16, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Red));

        // Every one of the eight data-driven types is actually in the fight, and each
        // aircraft carries the model it was fielded with (not a silent fallback).
        var fielded = sim.Aircraft.Select(a => a.Model.Name).Distinct().OrderBy(n => n).ToList();
        Assert.Equal(8, fielded.Count);
        foreach (var name in fielded)
            Assert.Contains(name, roster.Keys);

        // The standard ground/ship deployment comes along too.
        Assert.Equal(6, sim.GroundUnits.Count);
        Assert.Equal(2, sim.Ships.Count);
    }

    [Fact]
    public void Entity_Ids_Are_Unique_Across_Kinds()
    {
        // Run long enough that missiles and gun rounds are spawned (and some are live),
        // so the check covers every entity kind, not just the initial population.
        var sim = Run(Scenarios.Skirmish(7), 2_000);

        var ids = sim.AllEntities.Select(e => e.Id).ToList();
        var distinct = ids.Distinct().Count();
        Assert.True(ids.Count > 24, $"Expected live projectiles, got {ids.Count} entities");
        Assert.True(distinct == ids.Count,
            $"Entity ids must be unique across all kinds: {ids.Count} total, {distinct} distinct");
    }
}

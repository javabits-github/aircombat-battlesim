using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Simulation-level tests for the spatial weather rewiring (T3.3(b)): every per-entity
/// consumer (the flight model, the air/ground sensors, the missiles, the pilots) samples
/// the weather field at its own position via <c>sim.WeatherAt(pos)</c> instead of reading
/// the single global conditions. These pin that the wiring is real (a fronted battle
/// diverges from its no-front twin, so at least one consumer felt the field), that the
/// spatial path is deterministic, and that a spatially constant weather stays the
/// zero-overhead no-op (the backward-compatibility invariant at the sim level).
/// </summary>
public class SpatialWeatherSimTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>
    /// A front anchored over the central engagement zone, moving briskly east. A factory
    /// (not a shared instance): the weather object is mutable state (its clock advances
    /// with the battle), so each battle needs its own identically-configured instance.
    /// </summary>
    private static Weather MakeFront()
    {
        var front = Weather.FrontalPassage(40_000);
        front.FrontOriginX = 0.5; // anchored over the central engagement zone
        front.FrontSpeed = 15;    // brisk, so it sweeps across the box in the test window
        return front;
    }

    /// <summary>Run a battle to completion (or a tick cap) and return the sim.</summary>
    private static BattleSimulation Run(Scenario scenario, int maxTicks)
    {
        var sim = scenario.Build();
        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }

    // --- The position-aware lookup -------------------------------------------------

    [Fact]
    public void WeatherAt_Is_The_Global_Weather_When_No_Spatial_Variation()
    {
        // The backward-compatibility invariant at the sim level: with a spatially constant
        // weather the field is constant, so the position-aware lookup returns the global
        // weather itself (the same object, no allocation) at any position — existing
        // battles read exactly what they always read.
        var sim = NewSim(weather: Weather.Clear());
        foreach (var pos in new[]
        {
            Vec3.Zero,
            new Vec3(1_000, 2_000, 3_000),
            new Vec3(40_000, 40_000, 15_000),
        })
            Assert.Same(sim.Weather, sim.WeatherAt(pos));
    }

    [Fact]
    public void WeatherAt_Samples_The_Field_At_The_Position()
    {
        var sim = NewSim(weather: Weather.Shear());

        // At the surface the shear profile is 0: exactly the reference wind (a ground
        // entity feels the historical wind).
        var surface = sim.WeatherAt(new Vec3(20_000, 20_000, 0));
        Assert.Equal(sim.Weather.WindSpeed, surface.WindSpeed, 9);

        // At altitude the wind has sheared (stronger, veered): the snapshot differs from
        // the reference conditions, and the derived quantities follow the local wind.
        var high = sim.WeatherAt(new Vec3(20_000, 20_000, 15_000));
        Assert.NotEqual(sim.Weather.WindSpeed, high.WindSpeed, 6);
        Assert.NotEqual(sim.Weather.WindVector, high.WindVector);
    }

    [Fact]
    public void WeatherAt_Feels_The_Front_At_Its_Location()
    {
        // A front anchored at the map center: a point a full half-width behind the line is
        // inside its weather (cloudier, worse visibility, colder, wind shifted), a point a
        // full half-width ahead is in the reference air.
        var front = Weather.FrontalPassage(40_000);
        front.FrontOriginX = 0.5; // anchored at the map center
        var sim = NewSim(weather: front);

        var inside = sim.WeatherAt(new Vec3(10_000, 20_000, 0));
        var outside = sim.WeatherAt(new Vec3(30_000, 20_000, 0));

        Assert.True(inside.CloudCover > outside.CloudCover + 0.3,
            $"inside {inside.CloudCover:F2} vs outside {outside.CloudCover:F2}");
        Assert.True(inside.Visibility < outside.Visibility - 0.1,
            $"inside {inside.Visibility:F2} vs outside {outside.Visibility:F2}");
        Assert.True(inside.Temperature < outside.Temperature,
            $"the cold front should be cooler: inside {inside.Temperature:F1} vs outside {outside.Temperature:F1}");
        Assert.NotEqual(sim.Weather.WindVector, inside.WindVector); // the front's wind shift
    }

    [Fact]
    public void The_Global_Weather_Keeps_Reporting_The_Reference_Conditions()
    {
        // The HUD / TacView / battle-start-event consumers read the global weather object:
        // with a front (and shear) present it still reports the reference conditions,
        // annotated with markers — not the local conditions at any one point.
        var sim = NewSim(weather: Weather.FrontalPassage(40_000));
        Assert.Contains("front", sim.Weather.Summary);
        Assert.Contains("shear", sim.Weather.Summary);
    }

    // --- The consumers read the field ----------------------------------------------

    [Fact]
    public void A_Fronted_Battle_Diverges_From_Its_NoFront_Twin()
    {
        // The wiring test: the same skirmish (same seed) in clear air vs under a front
        // anchored over the central engagement zone. The front cuts sensor ranges and
        // missile Pk inside its band and shifts the wind, so if any consumer still read
        // the single global conditions (bypassing the field) the two battles would be
        // identical. They are not.
        const int seed = 7;

        var clear = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(Weather.Clear()), 2_000);
        var fronted = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(MakeFront()), 2_000);

        var maxDrift = 0.0;
        for (var i = 0; i < Math.Min(clear.Aircraft.Count, fronted.Aircraft.Count); i++)
            maxDrift = Math.Max(maxDrift, (clear.Aircraft[i].Pos - fronted.Aircraft[i].Pos).Length);
        Assert.True(maxDrift > 1.0,
            $"Expected the fronted battle to diverge from the clear twin; max aircraft drift {maxDrift:F2} m");
    }

    [Fact]
    public void A_Spatial_Battle_Is_Deterministic()
    {
        // The spatial path (per-entity field sampling, snapshot allocation) must be a pure
        // function of the seed: two identically configured fronted battles run to
        // identical states. The same pattern as BattleSmokeTests' determinism canary, over
        // the spatial path.
        const int seed = 7;

        var a = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(MakeFront()), 2_000);
        var b = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(MakeFront()), 2_000);

        AssertBattlesIdentical(a, b);
    }

    /// <summary>
    /// Full-state equality between two battles (the pattern from
    /// <c>BattleSmokeTests.Same_Seed_Produces_Identical_Battle_State</c>): aircraft,
    /// missiles, ground units, ships, bullets and the event log.
    /// </summary>
    private static void AssertBattlesIdentical(BattleSimulation a, BattleSimulation b)
    {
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

        Assert.Equal(a.GroundUnits.Count, b.GroundUnits.Count);
        for (var i = 0; i < a.GroundUnits.Count; i++)
        {
            Assert.Equal(a.GroundUnits[i].Position.X, b.GroundUnits[i].Position.X, 9);
            Assert.Equal(a.GroundUnits[i].Position.Y, b.GroundUnits[i].Position.Y, 9);
            Assert.Equal(a.GroundUnits[i].Alive, b.GroundUnits[i].Alive);
        }

        Assert.Equal(a.Ships.Count, b.Ships.Count);
        for (var i = 0; i < a.Ships.Count; i++)
        {
            Assert.Equal(a.Ships[i].Pos.X, b.Ships[i].Pos.X, 9);
            Assert.Equal(a.Ships[i].Pos.Y, b.Ships[i].Pos.Y, 9);
            Assert.Equal(a.Ships[i].Alive, b.Ships[i].Alive);
        }

        Assert.Equal(a.Bullets.Count, b.Bullets.Count);
        for (var i = 0; i < a.Bullets.Count; i++)
        {
            Assert.Equal(a.Bullets[i].Pos.X, b.Bullets[i].Pos.X, 9);
            Assert.Equal(a.Bullets[i].Pos.Y, b.Bullets[i].Pos.Y, 9);
            Assert.Equal(a.Bullets[i].Alive, b.Bullets[i].Alive);
        }

        Assert.Equal(a.Events.Count, b.Events.Count);
        for (var i = 0; i < a.Events.Count; i++)
        {
            Assert.Equal(a.Events[i].Type, b.Events[i].Type);
            Assert.Equal(a.Events[i].Message, b.Events[i].Message);
            Assert.Equal(a.Events[i].Time, b.Events[i].Time, 9);
        }
    }
}

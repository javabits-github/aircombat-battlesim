using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Behaviour tests for the time-varying <see cref="Weather"/> model. These pin the contract
/// that the weather is a deterministic function of the battle clock: static weather (zero
/// amplitudes) is bit-for-bit the historical fixed conditions, while a varying weather
/// oscillates smoothly within its physical bounds and drives the derived sensor/missile/wind
/// factors. The assertions are directional or bounded (not exact-value) so they are robust
/// to the lumped coefficients while still catching a broken or non-deterministic model.
/// </summary>
public class WeatherTests
{
    // --- Static weather (backward compatibility) ---------------------------------

    [Fact]
    public void Static_Weather_Is_Time_Invariant()
    {
        // The historical presets have zero amplitudes, so advancing the clock must not
        // change any value — existing battles play out exactly as before.
        foreach (var w in new[] { Weather.Clear(), Weather.Overcast(), Weather.Storm() })
        {
            var (vis, cloud, precip, wind, temp) =
                (w.Visibility, w.CloudCover, w.Precipitation, w.WindSpeed, w.Temperature);
            var sensor = w.SensorFactor;
            var missile = w.MissileFactor;
            var ir = w.IrFactor;
            var windVec = w.WindVector;

            w.Advance(10_000); // advance a long way

            Assert.Equal(vis, w.Visibility);
            Assert.Equal(cloud, w.CloudCover);
            Assert.Equal(precip, w.Precipitation);
            Assert.Equal(wind, w.WindSpeed);
            Assert.Equal(temp, w.Temperature);
            Assert.Equal(sensor, w.SensorFactor);
            Assert.Equal(missile, w.MissileFactor);
            Assert.Equal(ir, w.IrFactor);
            Assert.Equal(windVec, w.WindVector);
        }
    }

    [Fact]
    public void Static_Presets_Have_Zero_Amplitudes()
    {
        foreach (var w in new[] { Weather.Clear(), Weather.Overcast(), Weather.Storm() })
        {
            Assert.Equal(0, w.WindSpeedAmplitude);
            Assert.Equal(0, w.WindHeadingAmplitude);
            Assert.Equal(0, w.VisibilityAmplitude);
            Assert.Equal(0, w.CloudCoverAmplitude);
            Assert.Equal(0, w.PrecipitationAmplitude);
            Assert.Equal(0, w.TemperatureAmplitude);
        }
    }

    // --- Varying weather ---------------------------------------------------------

    [Fact]
    public void Varying_Presets_Have_NonZero_Amplitudes()
    {
        foreach (var w in new[] { Weather.ClearVarying(), Weather.OvercastVarying(), Weather.StormVarying() })
        {
            Assert.True(w.WindSpeedAmplitude > 0, "wind should gust");
            Assert.True(w.VisibilityAmplitude > 0, "visibility should swing");
            Assert.True(w.CloudCoverAmplitude > 0, "cloud should build/clear");
        }
    }

    [Fact]
    public void Varying_Weather_Oscillates_Within_Bounds()
    {
        // Sample each parameter over well beyond its longest period; it must actually vary
        // (reach different values) yet never leave its physical range.
        var w = Weather.OvercastVarying();
        var visMin = 2.0; var visMax = -1.0;
        var cloudMin = 2.0; var cloudMax = -1.0;
        var windMin = double.MaxValue; var windMax = double.MinValue;
        for (var i = 0; i < 400; i++) // 400 × 10 s = 4000 s, > the 3600 s temperature period
        {
            w.Advance(10);
            visMin = Math.Min(visMin, w.Visibility); visMax = Math.Max(visMax, w.Visibility);
            cloudMin = Math.Min(cloudMin, w.CloudCover); cloudMax = Math.Max(cloudMax, w.CloudCover);
            windMin = Math.Min(windMin, w.WindSpeed); windMax = Math.Max(windMax, w.WindSpeed);
        }

        Assert.True(visMax > visMin, "visibility should vary over time");
        Assert.True(cloudMax > cloudMin, "cloud cover should vary over time");
        Assert.True(windMax > windMin, "wind speed should gust");
        Assert.InRange(visMin, 0, 1); Assert.InRange(visMax, 0, 1);
        Assert.InRange(cloudMin, 0, 1); Assert.InRange(cloudMax, 0, 1);
        Assert.True(windMin >= 0, "wind speed must not go negative");
    }

    [Fact]
    public void Large_Amplitudes_Are_Clamped_To_Physical_Ranges()
    {
        // Even a degenerate (huge) amplitude must not push a parameter out of its valid range.
        var w = new Weather
        {
            Visibility = 1.0, VisibilityAmplitude = 5,
            CloudCover = 0.0, CloudCoverAmplitude = 5,
            Precipitation = 1.0, PrecipitationAmplitude = 5,
            WindSpeed = 0, WindSpeedAmplitude = 100,
            Temperature = 0, TemperatureAmplitude = 500,
        };
        for (var i = 0; i < 200; i++)
        {
            w.Advance(1);
            Assert.InRange(w.Visibility, 0, 1);
            Assert.InRange(w.CloudCover, 0, 1);
            Assert.InRange(w.Precipitation, 0, 1);
            Assert.True(w.WindSpeed >= 0 && w.WindSpeed <= 60);
            Assert.InRange(w.Temperature, -60, 60);
        }
    }

    [Fact]
    public void Weather_Is_Deterministic()
    {
        // Two identically-configured weathers advanced identically must always agree — the
        // trajectory is a pure function of the clock, never of an RNG or the wall clock.
        var a = Weather.StormVarying();
        var b = Weather.StormVarying();
        for (var i = 0; i < 500; i++)
        {
            a.Advance(1);
            b.Advance(1);
            Assert.Equal(a.Visibility, b.Visibility);
            Assert.Equal(a.CloudCover, b.CloudCover);
            Assert.Equal(a.Precipitation, b.Precipitation);
            Assert.Equal(a.WindSpeed, b.WindSpeed);
            Assert.Equal(a.WindHeading, b.WindHeading);
            Assert.Equal(a.Temperature, b.Temperature);
        }
    }

    [Fact]
    public void Varying_Weather_Changes_The_Derived_Factors()
    {
        // The whole point: the sensor/missile/wind factors the sim reads must move over time,
        // so the same engagement plays out differently as the weather evolves.
        var w = Weather.StormVarying();
        var sensorMin = 2.0; var sensorMax = -1.0;
        var missileMin = 2.0; var missileMax = -1.0;
        var irMin = 2.0; var irMax = -1.0;
        var windMin = double.MaxValue; var windMax = double.MinValue;
        for (var i = 0; i < 400; i++)
        {
            w.Advance(10);
            sensorMin = Math.Min(sensorMin, w.SensorFactor); sensorMax = Math.Max(sensorMax, w.SensorFactor);
            missileMin = Math.Min(missileMin, w.MissileFactor); missileMax = Math.Max(missileMax, w.MissileFactor);
            irMin = Math.Min(irMin, w.IrFactor); irMax = Math.Max(irMax, w.IrFactor);
            windMin = Math.Min(windMin, w.WindSpeed); windMax = Math.Max(windMax, w.WindSpeed);
        }
        Assert.True(sensorMax > sensorMin, "sensor factor should vary with the weather");
        Assert.True(missileMax > missileMin, "missile factor should vary with the weather");
        Assert.True(irMax > irMin, "IR factor should vary with the weather");
        Assert.True(windMax > windMin, "wind vector magnitude should gust");
    }

    [Fact]
    public void The_Ir_Factor_Is_1_When_Clear_And_0p16_In_A_Storm()
    {
        Assert.Equal(1.0, Weather.Clear().IrFactor, 9);
        // Storm: full cloud (1.0) + heavy precipitation (0.85):
        // 1 − 0.5·1.0 − 0.4·0.85 = 0.16.
        Assert.Equal(0.16, Weather.Storm().IrFactor, 9);
    }

    [Fact]
    public void The_Ir_Factor_Never_Drops_Below_0p1()
    {
        // Even a degenerate fully-clouded, fully-precipitating sky is clamped to the
        // 0.1 floor — IRST is degraded in a whiteout, but never gone entirely.
        var w = new Weather { CloudCover = 1.0, Precipitation = 1.0 };
        Assert.Equal(0.1, w.IrFactor, 9); // 1 − 0.5 − 0.4 = exactly the floor
    }

    // --- Simulation wiring -------------------------------------------------------

    /// <summary>
    /// A battle that stays alive for as long as the test needs: one aircraft per faction,
    /// on a huge fuel load and with no pilot (so it flies wings-level and never dives into
    /// terrain or runs out of fuel). <see cref="BattleSimulation.RecordStartingAircraft"/>
    /// is called so the battle-end check (a faction that started with aircraft) does not
    /// fire on tick one. The weather is the only thing under test; the jets just keep the
    /// sim clock (and thus the weather clock) running.
    /// </summary>
    private static BattleSimulation NewAliveSim(Weather weather)
    {
        var sim = NewSim(weather: weather);
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(4_000, 4_000, 5_000), fuel: 100_000);
        var red = NewAircraft(sim, Faction.Red, new Vec3(36_000, 36_000, 5_000), fuel: 100_000);
        sim.Aircraft.Add(blue);
        sim.Aircraft.Add(red);
        sim.RecordStartingAircraft();
        return sim;
    }

    [Fact]
    public void Sim_Advances_The_Weather_In_Lockstep_With_The_Clock()
    {
        var sim = NewAliveSim(Weather.OvercastVarying());
        Assert.Equal(0, sim.Weather.Time, 9);

        sim.Tick(0.1);
        Assert.Equal(0.1, sim.Weather.Time, 9);
        Assert.Equal(sim.Time, sim.Weather.Time, 9); // the weather clock tracks the sim clock

        sim.Tick(0.1);
        Assert.Equal(0.2, sim.Weather.Time, 9);
    }

    [Fact]
    public void Sim_Weather_Varies_Over_A_Battle()
    {
        // End-to-end: a battle fought in varying weather actually sees the conditions change
        // as it plays out (the HUD summary and the sensor/missile factors move with it).
        var sim = NewAliveSim(Weather.StormVarying());
        var min = double.MaxValue; var max = double.MinValue;
        for (var i = 0; i < 3_000; i++) // 300 s of battle time
        {
            sim.Tick(0.1);
            min = Math.Min(min, sim.Weather.Visibility);
            max = Math.Max(max, sim.Weather.Visibility);
        }
        Assert.False(sim.BattleOver, "the test battle should still be running");
        Assert.True(max > min, "the battle's visibility should vary over time");
        Assert.InRange(min, 0, 1);
        Assert.InRange(max, 0, 1);
    }
}

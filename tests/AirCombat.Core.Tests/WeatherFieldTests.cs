using AirCombat.Core;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Behaviour tests for the spatial half of the <see cref="Weather"/> model (T3.3): the
/// weather is a field sampled per position/altitude via <see cref="Weather.At"/>, with a
/// wind shear (altitude) and a moving front (location + time). These pin the contract that
/// the field is a pure function of (position, time) - deterministic - and that a weather
/// without spatial parameters is a constant field (bit-for-bit the historical behaviour).
/// The assertions are directional or bounded, so they are robust to the lumped coefficients
/// while still catching a broken or non-deterministic model.
/// </summary>
public class WeatherFieldTests
{
    private const double MapW = 40_000; // a 40 km map (the skirmish box)
    private const double MapD = 40_000;

    // --- Backward compatibility ---------------------------------------------------

    [Fact]
    public void Calm_Weather_Is_Still_A_Constant_Field()
    {
        // The backward-compatibility invariant (H2 onward): *calm* air - zero wind - has no
        // turbulence, so a weather without spatial parameters is still a constant field and
        // At() returns the weather itself (no allocation) with the same values everywhere.
        // Every canonical battle is Clear, so they are bit-for-bit the pre-H2 simulation.
        var positions = new[]
        {
            new Vec3(0, 0, 0),
            new Vec3(10_000, 20_000, 5_000),
            new Vec3(40_000, 40_000, 15_000),
            new Vec3(200_000, 300_000, 8_500),
        };
        // Clear, and a cloudy-but-calm weather (the scalar cloud without any wind): both calm.
        foreach (var w in new[]
        {
            Weather.Clear(),
            new Weather { CloudCover = 0.8, Visibility = 0.6 },
        })
        {
            Assert.False(w.HasSpatialVariation, $"{w.Summary} should have no spatial variation");
            Assert.Equal(0, w.TurbulenceIntensity, 9);
            foreach (var pos in positions)
            {
                var sample = w.At(pos, MapW, MapD);
                Assert.Same(w, sample); // the calm constant field is itself: same object, same values
            }
        }
    }

    [Fact]
    public void Windy_Weather_Samples_A_Gust_Carrying_Snapshot()
    {
        // H2: turbulence is a field property - the gust varies by position - so any weather
        // with wind samples a snapshot (not the weather itself). The scalar conditions stay
        // constant (no shear/front: the same wind/visibility/cloud/precip/temperature at
        // every position), but the gust channel is position-dependent and non-zero.
        var positions = new[]
        {
            new Vec3(0, 0, 0),
            new Vec3(10_000, 20_000, 5_000),
            new Vec3(40_000, 40_000, 15_000),
            new Vec3(200_000, 300_000, 8_500),
        };
        foreach (var w in new[]
        {
            Weather.Overcast(), Weather.Storm(),
            Weather.ClearVarying(), Weather.OvercastVarying(), Weather.StormVarying(),
        })
        {
            Assert.False(w.HasSpatialVariation, $"{w.Summary} should have no spatial variation");
            Assert.True(w.TurbulenceIntensity > 0, $"{w.Summary} (windy) should be turbulent");

            foreach (var pos in positions)
            {
                var sample = w.At(pos, MapW, MapD);
                Assert.NotSame(w, sample); // a gust-carrying snapshot, not the reference weather

                // The scalar field is unchanged: the snapshot reports the reference values.
                Assert.Equal(w.WindSpeed, sample.WindSpeed, 9);
                Assert.Equal(w.Visibility, sample.Visibility, 9);
                Assert.Equal(w.CloudCover, sample.CloudCover, 9);
                Assert.Equal(w.Precipitation, sample.Precipitation, 9);
                Assert.Equal(w.Temperature, sample.Temperature, 9);

                // The gust is non-zero wherever there is wind.
                Assert.NotEqual(Vec3.Zero, sample.TurbulenceGust);
            }

            // ...and position-dependent: the gusts at the first and last positions differ.
            Assert.NotEqual(w.At(positions[0], MapW, MapD).TurbulenceGust,
                w.At(positions[^1], MapW, MapD).TurbulenceGust);
        }
    }

    [Fact]
    public void The_Spatial_Presets_Are_Spatial_And_The_Historical_Ones_Are_Not()
    {
        Assert.True(Weather.FrontalPassage().HasSpatialVariation, "the front preset should vary spatially");
        Assert.True(Weather.FrontalPassage().HasFront);
        Assert.True(Weather.Shear().HasSpatialVariation, "the shear preset should vary spatially");
        Assert.False(Weather.Shear().HasFront, "shear alone is not a front");

        foreach (var w in new[]
        {
            Weather.Clear(), Weather.Overcast(), Weather.Storm(),
            Weather.ClearVarying(), Weather.OvercastVarying(), Weather.StormVarying(),
        })
            Assert.False(w.HasSpatialVariation, $"{w.Summary} (a historical preset) must stay spatially constant");
    }

    // --- Wind shear (altitude) ----------------------------------------------------

    [Fact]
    public void Wind_Shears_With_Altitude()
    {
        // The Shear preset: a 5 m/s easterly base wind, plus a 15 m/s shear from the
        // southeast (60°) building over a 3 km scale.
        var w = Weather.Shear();

        // At the surface the profile is 0: exactly the base wind (the historical behaviour
        // at sea level, so a ground unit feels no shear).
        var surface = w.At(new Vec3(0, 0, 0), MapW, MapD);
        Assert.Equal(w.WindSpeed, surface.WindSpeed, 9);
        Assert.Equal(w.WindHeading, surface.WindHeading, 9);

        // With altitude the wind strengthens and veers toward the shear direction.
        var atAlt = w.At(new Vec3(0, 0, 15_000), MapW, MapD); // 15 km = 5 scale heights
        var asymptote = w.WindVector + Vec3.FromHeading(w.ShearHeading) * w.ShearSpeed;
        Assert.True(atAlt.WindSpeed > w.WindSpeed, "the wind should strengthen with altitude");
        Assert.True(atAlt.WindSpeed < asymptote.Length, "the profile approaches (not exceeds) the full shear");
        Assert.True(Math.Abs(atAlt.WindSpeed - asymptote.Length) < 0.2,
            $"at 5 scale heights the profile is 1 − e⁻⁵ ≈ 0.993 of the asymptote, got {atAlt.WindSpeed:F3} vs {asymptote.Length:F3}");
        Assert.True(Math.Abs(atAlt.WindHeading - Vec3.HeadingOf(asymptote)) < 0.05,
            "the heading should veer toward the shear direction");

        // The speed grows monotonically with altitude (the base and shear point in
        // compatible directions, so the vector sum only grows).
        var previous = 0.0;
        for (var z = 0.0; z <= 15_000; z += 1_000)
        {
            var speed = w.At(new Vec3(0, 0, z), MapW, MapD).WindSpeed;
            Assert.True(speed >= previous - 1e-9, $"the wind speed should not fall with altitude (z={z:F0})");
            previous = speed;
        }
    }

    // --- Moving front (location + time) -------------------------------------------

    [Fact]
    public void Front_Sweeps_With_Time()
    {
        // A front (a band of cloud) moving east at 10 m/s, starting at the map center,
        // 10 km wide (+/-5 km around the line).
        var w = new Weather
        {
            CloudCover = 0.0, FrontCloudDelta = 1.0,
            FrontSpeed = 10, FrontHeading = Math.PI / 2,
            FrontWidth = 10_000,
            FrontOriginX = 0.5, FrontOriginY = 0.5,
        };

        var west = new Vec3(10_000, 20_000, 0);  // 10 km behind the line at t=0 -> inside
        var east = new Vec3(35_000, 20_000, 0);  // 15 km ahead of the line at t=0 -> outside

        // At t = 0: behind the front is inside it, ahead is clear.
        Assert.Equal(1.0, w.FrontBlend(west, MapW, MapD), 9);
        Assert.Equal(0.0, w.FrontBlend(east, MapW, MapD), 9);

        // The front reaches the east point at t = 15 km / 10 m/s = 1500 s (on the line:
        // half-affected), and the point is fully inside once the line is a half-width
        // (5 km) past it: t = 2000 s.
        w.Advance(1_500);
        Assert.Equal(0.5, w.FrontBlend(east, MapW, MapD), 9);
        Assert.Equal(0.5, w.At(east, MapW, MapD).CloudCover, 9); // the cloud follows the blend

        w.Advance(500);
        Assert.Equal(1.0, w.FrontBlend(east, MapW, MapD), 9);
        Assert.Equal(1.0, w.At(east, MapW, MapD).CloudCover, 9);

        // The west point was behind the line at t=0 and stays behind as it moves east.
        Assert.Equal(1.0, w.FrontBlend(west, MapW, MapD), 9);
    }

    [Fact]
    public void Front_Effects_Are_Exact_At_Full_Blend_And_Unchanged_Outside()
    {
        // A static front (speed 0 - a fixed bad-weather band) across the map center:
        // inside it the parameters shift by exactly their deltas; outside, untouched.
        var w = new Weather
        {
            CloudCover = 0.1, FrontCloudDelta = 0.7,
            Precipitation = 0.0, FrontPrecipitationDelta = 0.5,
            Visibility = 1.0, FrontVisibilityDelta = -0.4,
            Temperature = 15, FrontTemperatureDelta = -8,
            WindSpeed = 4, WindHeading = Math.PI / 2,
            FrontWindDelta = 12, FrontWindHeading = Math.PI / 4,
            FrontSpeed = 0, FrontHeading = Math.PI / 2, // the band runs north-south
            FrontWidth = 10_000,
            FrontOriginX = 0.5, FrontOriginY = 0.5,
        };

        var inside = w.At(new Vec3(0, 20_000, 0), MapW, MapD);      // 20 km behind -> full blend
        var outside = w.At(new Vec3(40_000, 20_000, 0), MapW, MapD); // 20 km ahead -> no blend

        Assert.Equal(0.8, inside.CloudCover, 9);   // 0.1 + 0.7
        Assert.Equal(0.5, inside.Precipitation, 9); // 0 + 0.5
        Assert.Equal(0.6, inside.Visibility, 9);   // 1.0 - 0.4
        Assert.Equal(7, inside.Temperature, 9);    // 15 - 8
        var expectedWind = w.WindVector + Vec3.FromHeading(Math.PI / 4) * 12;
        Assert.Equal(expectedWind.Length, inside.WindSpeed, 6);
        Assert.Equal(Vec3.HeadingOf(expectedWind), inside.WindHeading, 9);

        Assert.Equal(0.1, outside.CloudCover, 9);
        Assert.Equal(0.0, outside.Precipitation, 9);
        Assert.Equal(1.0, outside.Visibility, 9);
        Assert.Equal(15, outside.Temperature, 9);
        Assert.Equal(w.WindSpeed, outside.WindSpeed, 9); // the base wind, untouched
    }

    [Fact]
    public void Front_Effects_Never_Leave_Physical_Ranges()
    {
        // Even degenerate (huge) front deltas must clamp into the valid ranges, like the
        // time-oscillation amplitudes do.
        var w = new Weather
        {
            CloudCover = 0.9, FrontCloudDelta = 5,
            Precipitation = 0.9, FrontPrecipitationDelta = 5,
            Visibility = 0.1, FrontVisibilityDelta = -5,
            Temperature = -50, FrontTemperatureDelta = -20,
            WindSpeed = 55, FrontWindDelta = 30,
            FrontSpeed = 0, FrontWidth = 10_000, FrontOriginX = 0.5, FrontOriginY = 0.5,
        };
        var inside = w.At(new Vec3(0, 20_000, 0), MapW, MapD); // fully inside
        Assert.InRange(inside.CloudCover, 0, 1);
        Assert.InRange(inside.Precipitation, 0, 1);
        Assert.InRange(inside.Visibility, 0, 1);
        Assert.InRange(inside.Temperature, -60, 60);
        Assert.True(inside.WindSpeed >= 0 && inside.WindSpeed <= 60);
    }

    [Fact]
    public void Front_Origin_Is_Map_Relative()
    {
        // The front's t=0 anchor is a fraction of the map: a point exactly on the anchor
        // sits on the line (half-affected) regardless of the map's size.
        var small = new Weather { FrontCloudDelta = 1, FrontSpeed = 5, FrontHeading = Math.PI / 2, FrontWidth = 4_000, FrontOriginX = 0.25, FrontOriginY = 0.5 };
        var large = new Weather { FrontCloudDelta = 1, FrontSpeed = 5, FrontHeading = Math.PI / 2, FrontWidth = 4_000, FrontOriginX = 0.25, FrontOriginY = 0.5 };
        Assert.Equal(0.5, small.FrontBlend(new Vec3(0.25 * 40_000, 0.5 * 40_000, 0), 40_000, 40_000), 9);
        Assert.Equal(0.5, large.FrontBlend(new Vec3(0.25 * 400_000, 0.5 * 400_000, 0), 400_000, 400_000), 9);
    }

    [Fact]
    public void The_FrontalPassage_Preset_Scales_Its_Band_To_The_Map()
    {
        Assert.Equal(10_000, Weather.FrontalPassage(40_000).FrontWidth, 9);  // max(10 km, 10% of 40 km)
        Assert.Equal(40_000, Weather.FrontalPassage(400_000).FrontWidth, 9); // max(10 km, 10% of 400 km)
        Assert.Equal(20_000, Weather.FrontalPassage(null).FrontWidth, 9);    // the fixed default
    }

    // --- Determinism ----------------------------------------------------------------

    [Fact]
    public void Spatial_Weather_Is_Deterministic()
    {
        // Two identically-configured spatial weathers advanced identically must sample
        // bit-for-bit identically at every position: the field is a pure function of
        // (position, time) - no RNG, no wall clock.
        var a = Weather.FrontalPassage(40_000);
        var b = Weather.FrontalPassage(40_000);
        var positions = new[]
        {
            new Vec3(0, 0, 0),
            new Vec3(10_000, 5_000, 3_000),
            new Vec3(30_000, 35_000, 12_000),
        };
        for (var i = 0; i < 100; i++)
        {
            a.Advance(1);
            b.Advance(1);
            foreach (var pos in positions)
            {
                var sa = a.At(pos, MapW, MapD);
                var sb = b.At(pos, MapW, MapD);
                Assert.Equal(sa.WindSpeed, sb.WindSpeed);
                Assert.Equal(sa.WindHeading, sb.WindHeading);
                Assert.Equal(sa.Visibility, sb.Visibility);
                Assert.Equal(sa.CloudCover, sb.CloudCover);
                Assert.Equal(sa.Precipitation, sb.Precipitation);
                Assert.Equal(sa.Temperature, sb.Temperature);
                Assert.Equal(sa.SensorFactor, sb.SensorFactor);
                Assert.Equal(sa.SeaLevelDensity, sb.SeaLevelDensity);
            }
        }
    }

    // --- API contract ----------------------------------------------------------------

    [Fact]
    public void A_Front_Without_Map_Dimensions_Throws_But_A_Shear_Does_Not()
    {
        // The front's map-relative anchor cannot be resolved without the map size: that is
        // a caller error. A pure shear needs no map context at all.
        var front = new Weather { FrontCloudDelta = 0.5 };
        Assert.Throws<ArgumentException>(() => front.At(new Vec3(1_000, 1_000, 0)));
        Assert.Throws<ArgumentException>(() => front.FrontBlend(new Vec3(1_000, 1_000, 0)));

        var shear = new Weather { ShearSpeed = 10, ShearHeading = Math.PI / 3 };
        var sample = shear.At(new Vec3(1_000, 1_000, 500));
        Assert.NotEqual(shear.WindSpeed, sample.WindSpeed, 6); // the shear is felt at 500 m
    }
}

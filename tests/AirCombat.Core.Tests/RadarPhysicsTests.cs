using AirCombat.Core.Sensors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the shared radar-physics terms (T2.3(b)): the Doppler notch boundary and
/// the ground-clutter range factor.
/// </summary>
public class RadarPhysicsTests
{
    [Fact]
    public void The_Notch_Covers_Only_Near_Zero_Radial_Velocity()
    {
        Assert.True(RadarPhysics.InNotch(0));
        Assert.True(RadarPhysics.InNotch(30));    // the boundary is inclusive
        Assert.True(RadarPhysics.InNotch(-30));   // symmetric: closing and opening alike
        Assert.False(RadarPhysics.InNotch(31));   // a target closing/opening at combat speed
        Assert.False(RadarPhysics.InNotch(-31));  // is never in the notch
        Assert.False(RadarPhysics.InNotch(300));  // (a head-on BVR merge is hundreds of m/s)
    }

    [Fact]
    public void The_Clutter_Factor_Is_0p3_At_The_Surface_And_Above_0p99_By_1Km()
    {
        Assert.Equal(0.3, RadarPhysics.ClutterFactor(0), 9);
        Assert.True(RadarPhysics.ClutterFactor(1_000) > 0.99,
            $"Above ~1 km AGL the beam should be essentially clutter-free, got {RadarPhysics.ClutterFactor(1_000):F4}");
    }

    [Fact]
    public void The_Clutter_Factor_Is_Monotonic_In_Agl()
    {
        var prev = RadarPhysics.ClutterFactor(0);
        for (var agl = 10.0; agl <= 2_000; agl += 10)
        {
            var f = RadarPhysics.ClutterFactor(agl);
            Assert.True(f >= prev, $"The clutter factor must not decrease with altitude (AGL {agl:F0}: {f:F4} < {prev:F4})");
            prev = f;
        }
    }

    [Fact]
    public void Negative_Agl_Clamps_To_The_Surface_Value()
    {
        // A target below the local terrain is invalid; the factor must clamp to the
        // surface value, not amplify the clutter (e^(+x) would).
        Assert.Equal(RadarPhysics.ClutterFactor(0), RadarPhysics.ClutterFactor(-100), 9);
    }
}

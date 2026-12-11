using AirCombat.Core.Sensors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the shared radar-physics terms (T2.3(b)): the Doppler notch boundary and
/// the ground-clutter range factor — and the C7 track-quality terms: the scan ripple
/// and the track confirmation.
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

    // --- C7: the scan ripple ---------------------------------------------------------

    [Fact]
    public void The_Scan_Factor_Sweeps_The_Full_Band_Over_One_Rotation()
    {
        // Over a full azimuth sweep the factor must reach both ends of its band: 1.0
        // on the beam (the dwell) and 1 − ScanDepth on the far side — and never leave
        // the band. A coarse walk is enough: the cosine is smooth, so a 0.5° step
        // samples it to within 1e-5.
        var min = double.MaxValue;
        var max = double.MinValue;
        for (var az = 0.0; az < 2 * Math.PI; az += Math.PI / 360)
        {
            var f = RadarPhysics.ScanFactor(1.3, 7, az);
            Assert.InRange(f, 1.0 - RadarPhysics.ScanDepth - 1e-9, 1.0 + 1e-9);
            min = Math.Min(min, f);
            max = Math.Max(max, f);
        }

        Assert.True(max > 1.0 - 1e-3, $"the beam dwell should give the full quality, got max {max:F4}");
        Assert.True(min < 1.0 - RadarPhysics.ScanDepth + 1e-3,
            $"the far side should dip to 1 − ScanDepth, got min {min:F4}");
    }

    [Fact]
    public void The_Scan_Factor_Is_Periodic_In_The_Scan_Clock()
    {
        // One full rotation per ScanPeriod: the factor at t and at t + ScanPeriod (and
        // several rotations out — the phase wraps, the argument stays exact) agree.
        for (var i = 1; i <= 6; i++)
        {
            var az = i * 0.7;
            Assert.Equal(RadarPhysics.ScanFactor(1.3, 5, az), RadarPhysics.ScanFactor(1.3 + RadarPhysics.ScanPeriod, 5, az), 12);
            Assert.Equal(RadarPhysics.ScanFactor(1.3, 5, az), RadarPhysics.ScanFactor(1.3 + 10 * RadarPhysics.ScanPeriod, 5, az), 9);
        }
    }

    [Fact]
    public void Different_Radars_Sweep_Out_Of_Lockstep()
    {
        // The per-observer phase offset (a golden-ratio fraction of the id) must spread
        // consecutive ids: six radars at the same spot, same time, same target azimuth
        // see six different ripple factors — no two radars blink together.
        var factors = new[] { 1, 2, 3, 4, 5, 6 }
            .Select(id => RadarPhysics.ScanFactor(2.1, id, 1.1))
            .ToArray();
        Assert.True(factors.Distinct().Count() >= 5,
            $"the six radars should see distinct ripple factors, got [{string.Join(", ", factors.Select(f => f.ToString("F3")))}]");
        Assert.True(factors.Max() - factors.Min() > 0.1,
            $"the spread should be wide, got [{string.Join(", ", factors.Select(f => f.ToString("F3")))}]");
    }

    // --- C7: the track confirmation ---------------------------------------------------

    [Fact]
    public void The_Confirmation_Factor_Grows_With_The_Held_Time_And_Saturates()
    {
        Assert.Equal(1.0, RadarPhysics.ConfirmationFactor(0.0), 12);          // a fresh acquisition: no bonus
        Assert.Equal(1.0, RadarPhysics.ConfirmationFactor(-5.0), 12);         // invalid (negative) held time clamps
        Assert.Equal(1.0 + RadarPhysics.ConfirmBonus * (1 - Math.Exp(-1)), RadarPhysics.ConfirmationFactor(RadarPhysics.ConfirmTau), 9); // 63% at tau

        var prev = 1.0;
        for (var t = 0.5; t <= 60.0; t += 0.5)
        {
            var f = RadarPhysics.ConfirmationFactor(t);
            Assert.True(f >= prev, $"the confirmation must not decrease with held time (t {t:F1}: {f:F4} < {prev:F4})");
            Assert.True(f <= 1.0 + RadarPhysics.ConfirmBonus + 1e-12, $"the confirmation must saturate at 1 + bonus, got {f:F4}");
            prev = f;
        }

        Assert.True(RadarPhysics.ConfirmationFactor(60.0) > 1.0 + 0.99 * RadarPhysics.ConfirmBonus,
            "a minute of held track is essentially fully converged");
    }
}

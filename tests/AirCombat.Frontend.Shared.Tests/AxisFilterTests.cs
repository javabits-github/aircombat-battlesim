using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The axis shaping filter (<c>frontend-shared-core.md</c> section shared v1 contents: "dead zones,
/// smoothing, calibration"): center trim, gain, clamp, the bipolar vs. unipolar dead zone (with
/// rescale so full deflection still saturates), the dt-aware exponential smoothing, and the
/// guards. This is the pure calibration half of the input mapping - both front-ends' sticks and
/// tilt rigs feel identical because of it.
/// </summary>
public class AxisFilterTests
{
    // --- Pass-through ---------------------------------------------------------------------------

    [Fact]
    public void NoShaping_IsUnityPassThrough()
    {
        var filter = new AxisFilter(center: 0.0, gain: 1.0, deadZone: 0.0, smoothTau: 0.0, unipolar: false);
        Assert.Equal(0.5, filter.Next(0.5, 0.016), 9);
        Assert.Equal(-0.75, filter.Next(-0.75, 0.016), 9);
        Assert.Equal(1.0, filter.Next(1.0, 0.016), 9);
    }

    [Fact]
    public void CenterAndGain_AreAppliedInOrder_ThenClamped()
    {
        // (raw - center) * gain, clamped to [-1, 1].
        var filter = new AxisFilter(center: 0.1, gain: 2.0, deadZone: 0.0, smoothTau: 0.0, unipolar: false);
        Assert.Equal((0.6 - 0.1) * 2.0, filter.Next(0.6, 0.016), 9);   // 1.0 -> clamped to 1.0
        Assert.Equal(1.0, filter.Next(0.6, 0.016), 9);
        Assert.Equal((0.3 - 0.1) * 2.0, filter.Next(0.3, 0.016), 9);   // 0.4
        Assert.Equal(-1.0, filter.Next(-1.0, 0.016), 9);               // clamped low
    }

    [Fact]
    public void NonPositiveGain_FallsBackToUnity()
    {
        var filter = new AxisFilter(0.0, gain: 0.0, deadZone: 0.0, smoothTau: 0.0, unipolar: false);
        Assert.Equal(0.5, filter.Next(0.5, 0.016), 9);
    }

    [Fact]
    public void DeadZone_IsClampedToTheValidRange()
    {
        var filter = new AxisFilter(0.0, 1.0, deadZone: 5.0, smoothTau: 0.0, unipolar: false);
        Assert.Equal(0.999, filter.DeadZone, 9); // clamped below 1.0 (a full dead zone would erase the axis)
    }

    // --- Bipolar dead zone ----------------------------------------------------------------------

    [Theory]
    [InlineData(0.0, 0.0)]    // rest reads as center
    [InlineData(0.07, 0.0)]   // inside the 0.08 zone
    [InlineData(-0.07, 0.0)]
    [InlineData(0.08, 0.0)]   // exactly on the zone edge reads as center
    public void BipolarDeadZone_ZerosTheRestPosition(double raw, double expected)
    {
        var filter = new AxisFilter(0.0, 1.0, deadZone: 0.08, smoothTau: 0.0, unipolar: false);
        Assert.Equal(expected, filter.Next(raw, 0.016), 9);
    }

    [Fact]
    public void BipolarDeadZone_RescalesSoFullDeflectionStillSaturates()
    {
        var filter = new AxisFilter(0.0, 1.0, deadZone: 0.2, smoothTau: 0.0, unipolar: false);
        // (|v| - dz) / (1 - dz): 0.6 -> 0.5, 1.0 -> 1.0, -1.0 -> -1.0.
        Assert.Equal(0.5, filter.Next(0.6, 0.016), 9);
        Assert.Equal(1.0, filter.Next(1.0, 0.016), 9);
        Assert.Equal(-1.0, filter.Next(-1.0, 0.016), 9);
        Assert.Equal(-0.5, filter.Next(-0.6, 0.016), 9);
    }

    // --- Unipolar (trigger) dead zone ------------------------------------------------------------

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.05, 0.0)]   // on the 0.05 threshold
    [InlineData(0.04, 0.0)]   // inside
    public void UnipolarDeadZone_ZerosTheReleasedEnd(double raw, double expected)
    {
        var filter = new AxisFilter(0.0, 1.0, deadZone: 0.05, smoothTau: 0.0, unipolar: true);
        Assert.Equal(expected, filter.Next(raw, 0.016), 9);
    }

    [Fact]
    public void UnipolarDeadZone_RescalesToFullPull()
    {
        var filter = new AxisFilter(0.0, 1.0, deadZone: 0.2, smoothTau: 0.0, unipolar: true);
        // (v - threshold) / (1 - dz): 0.6 -> 0.5, 1.0 -> 1.0.
        Assert.Equal(0.5, filter.Next(0.6, 0.016), 9);
        Assert.Equal(1.0, filter.Next(1.0, 0.016), 9);
    }

    // --- Smoothing --------------------------------------------------------------------------------

    [Fact]
    public void ZeroTau_IsInstant_NoGlide()
    {
        var filter = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.0, unipolar: false);
        filter.Next(1.0, 0.016);
        Assert.Equal(-1.0, filter.Next(-1.0, 0.016), 9); // jumps, no inertia
    }

    [Fact]
    public void Smoothing_SeedsOnTheFirstSample_ThenGlidesTowardsTheTarget()
    {
        var filter = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.1, unipolar: false);

        // First sample seeds the filter (no startup ramp from zero).
        Assert.Equal(0.0, filter.Next(0.0, 0.016), 9);

        // A step to 1.0 glides partway: alpha = 1 - e^(-dt/tau) = 1 - e^(-0.16) ~ 0.148.
        var second = filter.Next(1.0, 0.016);
        var alpha = 1.0 - Math.Exp(-0.016 / 0.1);
        Assert.Equal(alpha, second, 9);
        Assert.InRange(second, 0.0, 1.0);

        // Repeated samples converge towards the target.
        var prev = second;
        for (var i = 0; i < 200; i++)
        {
            prev = filter.Next(1.0, 0.016);
        }

        Assert.Equal(1.0, prev, 3);
    }

    [Fact]
    public void Smoothing_IsFrameRateIndependent_ViaDt()
    {
        // The same total time at two frame rates lands (near) the same smoothed value.
        var slow = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.1, unipolar: false);
        var fast = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.1, unipolar: false);
        slow.Next(0.0, 0.0); // seed
        fast.Next(0.0, 0.0);

        // 1.0 s of ramp: 10 big steps vs 100 small steps.
        for (var i = 0; i < 10; i++)
        {
            slow.Next(1.0, 0.1);
        }

        for (var i = 0; i < 100; i++)
        {
            fast.Next(1.0, 0.01);
        }

        Assert.Equal(slow.Next(1.0, 0.0), fast.Next(1.0, 0.0), 2); // dt=0 holds; both are ~1.0
        Assert.InRange(fast.Next(1.0, 0.01), 0.99, 1.0);
    }

    [Fact]
    public void NonPositiveDt_HoldsTheSmoothedValue_ButStillSeeds()
    {
        var filter = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.1, unipolar: false);
        Assert.Equal(0.5, filter.Next(0.5, 0.0), 9);   // dt=0 seeds to the target
        Assert.Equal(0.5, filter.Next(1.0, 0.0), 9);   // dt=0 holds (no advance toward 1.0)
        Assert.Equal(0.5, filter.Next(1.0, -1.0), 9);  // negative dt is treated as no advance
    }

    // --- Reset ------------------------------------------------------------------------------------

    [Fact]
    public void Reset_ClearsTheSmoothedState()
    {
        var filter = new AxisFilter(0.0, 1.0, 0.0, smoothTau: 0.1, unipolar: false);
        filter.Next(1.0, 0.016);
        filter.Reset();
        // After a reset the next sample re-seeds rather than gliding from a stale value.
        Assert.Equal(0.0, filter.Next(0.0, 0.016), 9);
    }
}
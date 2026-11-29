using AirCombat.Core.Air;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the aspect-dependent RCS model (T2.3(a)): the front/side/rear anchors,
/// the linear interpolation between them, left/right symmetry, and the scalar fallback
/// for models that declare only a single RCS.
/// </summary>
public class RcsTests
{
    /// <summary>A test airframe with the given aspect values (all other fields conventional).</summary>
    private static AircraftModel Model(double rcs = 1.0, double front = 0, double side = 0, double rear = 0) => new()
    {
        Name = "Test", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = rcs, RcsFront = front, RcsSide = side, RcsRear = rear,
    };

    [Fact]
    public void Scalar_Fallback_When_No_Aspect_Values_Are_Set()
    {
        var m = Model(rcs: 0.05); // only the nominal scalar
        Assert.Equal(0.05, m.RcsAt(0), 9);
        Assert.Equal(0.05, m.RcsAt(Math.PI / 2), 9);
        Assert.Equal(0.05, m.RcsAt(-Math.PI / 3), 9);
        Assert.Equal(0.05, m.RcsAt(Math.PI), 9);
    }

    [Fact]
    public void The_Three_Aspect_Angles_Return_The_Three_Anchors()
    {
        var m = Model(front: 0.0025, side: 0.025, rear: 0.02);
        Assert.Equal(0.0025, m.RcsAt(0), 9);       // dead ahead
        Assert.Equal(0.025, m.RcsAt(Math.PI / 2), 9);  // broadside right
        Assert.Equal(0.025, m.RcsAt(-Math.PI / 2), 9); // broadside left
        Assert.Equal(0.02, m.RcsAt(Math.PI), 9);    // dead astern
        Assert.Equal(0.02, m.RcsAt(-Math.PI), 9);   // ... from either side
    }

    [Fact]
    public void The_Interpolation_Is_Symmetric_Left_And_Right()
    {
        var m = Model(front: 0.0025, side: 0.075, rear: 0.025);
        foreach (var theta in new[] { 0.1, 0.5, 1.0, 1.5, 2.0, 2.6, 3.0 })
            Assert.Equal(m.RcsAt(theta), m.RcsAt(-theta), 9);
    }

    [Fact]
    public void The_Interpolation_Is_Linear_Between_Anchors()
    {
        var m = Model(front: 0.0025, side: 0.075, rear: 0.025);
        // Midway between front (0°) and side (90°): the mean of the two anchors.
        Assert.Equal((0.0025 + 0.075) / 2, m.RcsAt(Math.PI / 4), 9);
        // Midway between side (90°) and rear (180°): the mean of those two.
        Assert.Equal((0.075 + 0.025) / 2, m.RcsAt(3 * Math.PI / 4), 9);
    }

    [Fact]
    public void A_Stealth_Airframe_Is_Smaller_Nose_On_Than_Broadside()
    {
        var m = Model(front: 0.0025, side: 0.075, rear: 0.025);
        // Monotonic from the front anchor out to the side anchor ...
        Assert.True(m.RcsAt(0) < m.RcsAt(Math.PI / 4) && m.RcsAt(Math.PI / 4) < m.RcsAt(Math.PI / 2));
        // ... and the nose-on lobe is the smallest of the three.
        Assert.True(m.RcsAt(0) < m.RcsAt(Math.PI / 2) && m.RcsAt(0) < m.RcsAt(Math.PI));
    }

    [Fact]
    public void Negative_Aspect_Values_Clamp_To_Zero()
    {
        var m = Model(rcs: -1, front: -0.5, side: 2, rear: -1);
        Assert.Equal(0, m.RcsAt(0), 9);   // invalid front anchor clamps
        Assert.Equal(0, m.RcsAt(Math.PI), 9); // invalid rear anchor clamps
        Assert.Equal(2, m.RcsAt(Math.PI / 2), 9); // a valid anchor is untouched
    }
}

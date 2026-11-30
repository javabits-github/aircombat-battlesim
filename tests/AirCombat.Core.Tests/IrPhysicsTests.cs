using AirCombat.Core.Sensors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the shared IRST physics terms (T2.4(a)): the aspect signature factor
/// (the exhaust plume makes the rear hottest, the nose-on aspect coolest) and the
/// altitude factor (a near-ground target blends into the warm ground background).
/// </summary>
public class IrPhysicsTests
{
    [Fact]
    public void The_Aspect_Factor_Hits_Its_Front_Side_And_Rear_Anchors()
    {
        Assert.Equal(0.4, IrPhysics.AspectFactor(0), 9);            // nose-on: coolest
        Assert.Equal(0.7, IrPhysics.AspectFactor(Math.PI / 2), 9);   // abeam
        Assert.Equal(1.0, IrPhysics.AspectFactor(Math.PI), 9);       // astern: the plume, hottest
    }

    [Fact]
    public void The_Aspect_Factor_Is_Symmetric_In_Left_And_Right()
    {
        // A target abeam to the left is just as hot as one abeam to the right: only the
        // front-to-rear sweep of the plume matters, not which wing is showing.
        for (var a = 0.0; a <= Math.PI + 1e-9; a += 0.1)
            Assert.Equal(IrPhysics.AspectFactor(a), IrPhysics.AspectFactor(-a), 9);
    }

    [Fact]
    public void The_Aspect_Factor_Is_Monotonic_From_Front_To_Rear()
    {
        // Sweeping from nose-on to dead astern the signature must only heat up — a dip
        // would let a target "hide" at some aspect and reappear at the next.
        var prev = IrPhysics.AspectFactor(0);
        for (var a = 0.01; a <= Math.PI + 1e-9; a += 0.01)
        {
            var f = IrPhysics.AspectFactor(a);
            Assert.True(f >= prev, $"The signature must heat up toward the rear (aspect {a:F2} rad: {f:F4} < {prev:F4})");
            prev = f;
        }
    }

    [Fact]
    public void The_Altitude_Factor_Is_0p6_At_The_Surface_And_Above_0p98_By_10Km()
    {
        Assert.Equal(0.6, IrPhysics.AltitudeFactor(0), 9);
        Assert.True(IrPhysics.AltitudeFactor(10_000) > 0.98,
            $"Above ~10 km the cold sky is a clean background, got {IrPhysics.AltitudeFactor(10_000):F4}");
    }

    [Fact]
    public void The_Altitude_Factor_Is_Monotonic_In_Agl()
    {
        var prev = IrPhysics.AltitudeFactor(0);
        for (var agl = 10.0; agl <= 15_000; agl += 10)
        {
            var f = IrPhysics.AltitudeFactor(agl);
            Assert.True(f >= prev, $"The signature must not fade with altitude (AGL {agl:F0}: {f:F4} < {prev:F4})");
            prev = f;
        }
    }

    [Fact]
    public void Negative_Agl_Clamps_To_The_Surface_Value()
    {
        // A target below the local terrain is invalid; the factor must clamp to the
        // surface value, not amplify the signature (e^(+x) would).
        Assert.Equal(IrPhysics.AltitudeFactor(0), IrPhysics.AltitudeFactor(-100), 9);
    }
}

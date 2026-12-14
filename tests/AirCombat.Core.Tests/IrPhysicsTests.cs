using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the shared IRST physics terms (T2.4(a)): the aspect signature factor
/// (the exhaust plume makes the rear hottest, the nose-on aspect coolest) and the
/// altitude factor (a near-ground target blends into the warm ground background).
/// T4.3(b) adds the launch-gate terms: the signature aspect (the same target-as-seen
/// geometry the air sensor computes) and the aspect-scaled IR seeker lock range.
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
        // Sweeping from nose-on to dead astern the signature must only heat up - a dip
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

    // --- T4.3(b): the signature aspect and the seeker lock range ---------------------

    [Fact]
    public void SignatureAspect_Is_Zero_Dead_Ahead_And_Pi_Dead_Astem()
    {
        // The signature aspect is the angle between the target's heading and the bearing
        // from the target to the observer. A target flying north (heading 0): an observer
        // dead ahead of it (north) reads 0 - the cold nose faces the observer; dead astern
        // (south) reads +/-π - the exhaust plume faces the observer; abeam reads +/-π/2.
        var target = new Vec3(0, 0, 8_000);
        const double heading = 0.0; // north
        Assert.Equal(0.0, IrPhysics.SignatureAspect(target + new Vec3(0, 1_000, 0), target, heading), 9);
        Assert.Equal(Math.PI, Math.Abs(IrPhysics.SignatureAspect(target + new Vec3(0, -1_000, 0), target, heading)), 9);
        Assert.Equal(Math.PI / 2, Math.Abs(IrPhysics.SignatureAspect(target + new Vec3(1_000, 0, 0), target, heading)), 9);
        Assert.Equal(Math.PI / 2, Math.Abs(IrPhysics.SignatureAspect(target + new Vec3(-1_000, 0, 0), target, heading)), 9);
    }

    [Fact]
    public void SignatureAspect_Flips_With_The_Targets_Heading()
    {
        // The aspect follows the *target's* heading, not the observer's: the same observer
        // position reads front when the target flies at it and astern when it flies away.
        var target = new Vec3(0, 0, 8_000);
        var observer = target + new Vec3(0, 1_000, 0); // north of the target
        Assert.Equal(0.0, IrPhysics.SignatureAspect(observer, target, 0.0), 9); // target heads at the observer
        Assert.Equal(Math.PI, Math.Abs(IrPhysics.SignatureAspect(observer, target, Math.PI)), 9); // target heads away
    }

    [Fact]
    public void SeekerLockRange_Scales_With_The_Aspect_And_The_Weather()
    {
        // T4.3(b): the seeker's lock range is the best-aspect (rear) range times the
        // target's IR signature strength and the weather factor.
        const double Lock = 4_000;
        Assert.Equal(1_600, IrPhysics.SeekerLockRange(Lock, 0.0, 1.0), 9);         // nose-on: 0.4x
        Assert.Equal(2_800, IrPhysics.SeekerLockRange(Lock, Math.PI / 2, 1.0), 9); // abeam: 0.7x
        Assert.Equal(4_000, IrPhysics.SeekerLockRange(Lock, Math.PI, 1.0), 9);     // astern: 1.0x
        Assert.Equal(3_200, IrPhysics.SeekerLockRange(Lock, Math.PI, 0.8), 9);     // weather scales linearly
        // Monotonic from front to rear: the lock range only grows as the hot side swings
        // around - a dip would let an aspect "hide" at one range and reappear at the next.
        var prev = IrPhysics.SeekerLockRange(Lock, 0.0, 1.0);
        for (var a = 0.01; a <= Math.PI + 1e-9; a += 0.01)
        {
            var r = IrPhysics.SeekerLockRange(Lock, a, 1.0);
            Assert.True(r >= prev - 1e-9,
                $"The lock range must grow toward the rear (aspect {a:F2} rad: {r:F1} < {prev:F1})");
            prev = r;
        }
    }
}

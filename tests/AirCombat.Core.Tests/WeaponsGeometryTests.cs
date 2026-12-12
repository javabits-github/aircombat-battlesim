using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// The shared geometry predicates (F1): the seeker gimbal cone test — the single policy
/// source both the live fly-out (<see cref="MissileGuidance"/>) and the gate's two-body
/// prediction (<see cref="MissileIntercept"/>) ask, so the two can never disagree on the
/// geometry that decides seeker lock (the B1 lesson).
/// </summary>
public class WeaponsGeometryTests
{
    // --- SeekerInGimbal ---------------------------------------------------------------

    [Fact]
    public void SeekerInGimbal_Target_Inside_The_Cone_Is_Tracked()
    {
        // The target dead ahead (0 rad off the missile's axis) and comfortably inside a
        // realistic ~20° field of regard.
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, 2_000, 0), 0.35));
        // 0.3 rad (~17°) off-axis: still inside the 0.35 rad cone.
        var offAxis = new Vec3(Math.Sin(0.3), Math.Cos(0.3), 0) * 2_000;
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, offAxis, 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Target_Outside_The_Cone_Is_Blind()
    {
        // The target 90° abeam — far outside any seeker's field of regard: the hard break
        // / overshoot geometry the gimbal exists for.
        var axis = new Vec3(0, 1, 0);
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(2_000, 0, 0), 0.35));
        // Behind the missile (the overshoot geometry): also blind.
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, -2_000, 0), 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Zero_Limit_Is_Unlimited()
    {
        // The documented unlimited sentinel (the loader's zero convention): even a target
        // dead abeam or behind tracks — the legacy behavior, and what the bomb file (no
        // seeker at all) and the synthetic test types rely on.
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(2_000, 0, 0), 0));
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, -2_000, 0), 0));
    }

    [Fact]
    public void SeekerInGimbal_Degenerate_Vectors_Impose_No_Constraint()
    {
        // A stalled missile (zero velocity) or a coincident position (zero range) has no
        // defined axis/LOS: the test must not produce NaN or a spurious blind verdict —
        // it imposes no constraint (the guidance falls through to the other gates).
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(Vec3.Zero, new Vec3(2_000, 0, 0), 0.35));
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, Vec3.Zero, 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Is_Scale_Invariant()
    {
        // The test normalizes both inputs: the raw (non-unit) velocity and range vectors
        // the callers hold give the same verdict as their normalized forms.
        var axis = new Vec3(0, 850, 0);
        var inside = new Vec3(Math.Sin(0.3), Math.Cos(0.3), 0) * 2_000;
        var outside = new Vec3(2_000, 0, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, inside, 0.35));
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, outside, 0.35));
    }
}

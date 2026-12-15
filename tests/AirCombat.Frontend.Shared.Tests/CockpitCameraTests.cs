using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The cockpit camera (W6): the rigid attachment (the eye rides the jet's basis - the pose is a
/// pure function of the jet's state, no easing or history), the eye offset's placement (canopy
/// centerline, under the apex, mid-cockpit), the roll-through (the up axis swings with the jet -
/// the difference from the chase camera's world-up design), and the guards.
/// </summary>
public class CockpitCameraTests
{
    // The pose math carries transcendental round-off (cos(pi/2) ~ 6e-17, not exact zero), so the
    // vector pins compare component-wise at 9 decimal places.
    private static void AssertVec(Vec3 expected, Vec3 actual)
    {
        Assert.Equal(expected.X, actual.X, 9);
        Assert.Equal(expected.Y, actual.Y, 9);
        Assert.Equal(expected.Z, actual.Z, 9);
    }

    // --- The rigid attachment ------------------------------------------------------------------------------

    [Fact]
    public void LevelNorth_PutsTheEyeOnTheCanopyCenterline()
    {
        var jet = new Vec3(1_000, 2_000, 8_000);

        var pose = CockpitCamera.Pose(jet, 0.0, 0.0, 0.0);

        // The eye offset (0, 0.8, 3.0) in the basis's local frame (x = right, y = up, z = nose):
        // facing north level, up is world up and the nose is north, so the eye sits 3.0 m north
        // of the jet's origin and 0.8 m above it (under the canopy apex).
        AssertVec(new Vec3(1_000, 2_000 + 3.0, 8_000 + 0.8), pose.Position);
        AssertVec(new Vec3(0, 1, 0), pose.Forward); // the nose
        AssertVec(new Vec3(0, 0, 1), pose.Up);      // world up (level flight)
    }

    [Fact]
    public void ThePose_RidesTheJetsAttitude()
    {
        var jet = new Vec3(0, 0, 8_000);

        // Facing east, 20-degree climb, 45-degree right roll: the eye swings with the basis, the
        // sight line is the nose, the up axis is the canopy.
        var pose = CockpitCamera.Pose(jet, Math.PI / 2, 0.35, Math.PI / 4);
        var basis = JetAttitude.FromAngles(Math.PI / 2, 0.35, Math.PI / 4);
        var e = CockpitCamera.EyeOffsetLocal;

        Assert.Equal(jet + basis.Right * e.X + basis.Up * e.Y + basis.Forward * e.Z, pose.Position);
        Assert.Equal(basis.Forward, pose.Forward);
        Assert.Equal(basis.Up, pose.Up);
    }

    [Fact]
    public void TheCamera_RollsWithTheJet()
    {
        // The cockpit camera's whole reason to exist: at +90 roll the up axis is no longer world
        // up - the canopy axis points east (the jet's right), so the rendered horizon tilts
        // through the turn. (The chase camera keeps world up by design - the two differ here.)
        var pose = CockpitCamera.Pose(Vec3.Zero, 0.0, 0.0, Math.PI / 2);

        AssertVec(new Vec3(1, 0, 0), pose.Up);
        AssertVec(new Vec3(0, 1, 0), pose.Forward);
    }

    [Fact]
    public void ThePose_IsAStatelessFunction()
    {
        // No easing, no history: the same jet state always gives the same pose (the chase
        // camera's smooth-follow does not apply inside the airframe).
        var a = CockpitCamera.Pose(new Vec3(0, 0, 5_000), 1.1, 0.2, -0.4);
        var b = CockpitCamera.Pose(new Vec3(0, 0, 5_000), 1.1, 0.2, -0.4);

        Assert.Equal(a, b);
    }

    // --- The guards -------------------------------------------------------------------------------------------

    [Fact]
    public void NonFiniteAngles_ReadAsLevelNorth()
    {
        var pose = CockpitCamera.Pose(new Vec3(0, 0, 5_000), double.NaN, 0.0, double.NaN);

        Assert.Equal(CockpitCamera.Pose(new Vec3(0, 0, 5_000), 0.0, 0.0, 0.0), pose);
        Assert.All(
            new[] { pose.Position.X, pose.Position.Y, pose.Position.Z },
            v => Assert.False(double.IsNaN(v)));
    }
}
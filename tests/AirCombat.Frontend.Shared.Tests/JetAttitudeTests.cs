using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The shared attitude basis (W6): the level-flight case (the derivation the W4 chase view
/// shipped with, corrected - its forward formula had Y and Z swapped), the roll convention
/// (+ roll = right wing down, canopy to the right), pitch riding <see
/// cref="ChaseCamera.ForwardFrom"/>, orthonormality at every angle, and the guards (non-finite
/// angles read as level north, never NaN).
/// </summary>
public class JetAttitudeTests
{
    // The basis math carries transcendental round-off (cos(pi/2) ~ 6e-17, not exact zero), so
    // the vector pins compare component-wise at 9 decimal places.
    private static void AssertVec(Vec3 expected, Vec3 actual)
    {
        Assert.Equal(expected.X, actual.X, 9);
        Assert.Equal(expected.Y, actual.Y, 9);
        Assert.Equal(expected.Z, actual.Z, 9);
    }

    // --- Level flight -------------------------------------------------------------------------------

    [Fact]
    public void LevelNorth_IsTheCanonicalBasis()
    {
        var b = JetAttitude.FromAngles(0.0, 0.0, 0.0);

        // The sim's axes: X = east, Y = north, Z = up. Facing north, the right wing points east,
        // the canopy points up, the nose points north - the same direction Aircraft.Velocity
        // points at heading 0 (FromHeading(0) = +Y).
        AssertVec(new Vec3(1, 0, 0), b.Right);
        AssertVec(new Vec3(0, 0, 1), b.Up);
        AssertVec(new Vec3(0, 1, 0), b.Forward);
    }

    [Fact]
    public void LevelEast_RidesTheHeading()
    {
        var b = JetAttitude.FromAngles(Math.PI / 2, 0.0, 0.0);

        AssertVec(new Vec3(0, -1, 0), b.Right); // facing east, the right wing points south
        AssertVec(new Vec3(0, 0, 1), b.Up);
        AssertVec(new Vec3(1, 0, 0), b.Forward);
    }

    // --- Roll ------------------------------------------------------------------------------------------

    [Fact]
    public void RollPositive_DropsTheRightWing()
    {
        // +90 degrees of roll facing north: the right wing points straight down, the canopy
        // points straight right (east) - the sim's Bank + RollAttitude convention, pinned by the
        // derivation (f x right = -up, so + roll swings the wing toward -up).
        var b = JetAttitude.FromAngles(0.0, 0.0, Math.PI / 2);

        AssertVec(new Vec3(0, 0, -1), b.Right);
        AssertVec(new Vec3(1, 0, 0), b.Up);
        AssertVec(new Vec3(0, 1, 0), b.Forward); // the nose is untouched by roll
    }

    [Fact]
    public void RollNineZero_EastKeepsTheCanopyRight()
    {
        // Facing east at +90 roll: the right wing still points down, the canopy now faces south
        // (the jet's own right side) - the roll acts about the flight axis, not the world axes.
        var b = JetAttitude.FromAngles(Math.PI / 2, 0.0, Math.PI / 2);

        AssertVec(new Vec3(0, 0, -1), b.Right);
        AssertVec(new Vec3(0, -1, 0), b.Up);
        AssertVec(new Vec3(1, 0, 0), b.Forward);
    }

    // --- Pitch + orthonormality --------------------------------------------------------------------------

    [Fact]
    public void Pitch_RidesTheNoseDirection()
    {
        // A 30-degree climb north: the nose tilts up (cos 30 north, sin 30 up) and the basis
        // stays orthonormal (the right wing stays level - the standard yaw-pitch convention).
        var b = JetAttitude.FromAngles(0.0, Math.PI / 6, 0.0);

        Assert.Equal(ChaseCamera.ForwardFrom(0.0, Math.PI / 6), b.Forward);
        AssertVec(new Vec3(0, Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6)), b.Forward);
        Assert.Equal(1.0, b.Right.Length, 9);
        Assert.Equal(0.0, Vec3.Dot(b.Right, b.Forward), 9);
        Assert.Equal(0.0, Vec3.Dot(b.Up, b.Forward), 9);
        Assert.Equal(0.0, Vec3.Dot(b.Right, b.Up), 9);
    }

    [Fact]
    public void TheBasis_IsOrthonormalAtEveryAngle()
    {
        // A spread of headings / pitches / rolls (deterministic - the test is the pin): every
        // axis is unit, every pair orthogonal, and the roll never degrades the frame.
        foreach (var (h, p, r) in new[]
                 {
                     (0.0, 0.0, 0.0), (1.0, -0.3, 0.5), (2.5, 0.9, -1.2), (3.0, -1.4, 2.9),
                     (4.5, 0.2, 3.1), (5.9, -0.7, -3.0), (0.3, 1.5, 1.5),
                 })
        {
            var b = JetAttitude.FromAngles(h, p, r);
            Assert.Equal(1.0, b.Right.Length, 9);
            Assert.Equal(1.0, b.Up.Length, 9);
            Assert.Equal(1.0, b.Forward.Length, 9);
            Assert.Equal(0.0, Vec3.Dot(b.Right, b.Forward), 9);
            Assert.Equal(0.0, Vec3.Dot(b.Up, b.Forward), 9);
            Assert.Equal(0.0, Vec3.Dot(b.Right, b.Up), 9);
        }
    }

    // --- Guards + determinism ------------------------------------------------------------------------------

    [Fact]
    public void NonFiniteAngles_ReadAsLevelNorth()
    {
        var b = JetAttitude.FromAngles(double.NaN, double.PositiveInfinity, double.NegativeInfinity);

        Assert.Equal(JetAttitude.FromAngles(0.0, 0.0, 0.0), b);
        Assert.All(
            new[] { b.Right, b.Up, b.Forward },
            v => Assert.All(new[] { v.X, v.Y, v.Z }, c => Assert.False(double.IsNaN(c))));
    }

    [Fact]
    public void TheBasis_IsDeterministic()
    {
        static JetBasis Run() => JetAttitude.FromAngles(1.234, -0.567, 2.345);

        Assert.Equal(Run(), Run());
    }
}
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Unit tests for the vector math (<see cref="Vec3"/>) and scalar helpers
/// (<see cref="MathUtil"/>). These are the leaves of the dependency graph — every other
/// subsystem (flight, sensors, weapons, AI) builds on them — so a sign or convention
/// error here silently corrupts the whole sim. The tests pin the heading convention
/// (0 = north/+Y, increasing clockwise) and the basic vector algebra.
/// </summary>
public class Vec3MathUtilTests
{
    // --- Vec3: heading convention ------------------------------------------------

    [Fact]
    public void FromHeading_Zero_Is_North_PlusY()
    {
        var v = Vec3.FromHeading(0);
        Assert.Equal(0, v.X, 9);
        Assert.Equal(1, v.Y, 9);
        Assert.Equal(0, v.Z, 9);
    }

    [Fact]
    public void FromHeading_QuarterTurn_Is_East_PlusX()
    {
        var v = Vec3.FromHeading(Math.PI / 2);
        Assert.Equal(1, v.X, 9);
        Assert.Equal(0, v.Y, 9);
    }

    [Fact]
    public void FromHeading_HalfTurn_Is_South_MinusY()
    {
        var v = Vec3.FromHeading(Math.PI);
        Assert.Equal(0, v.X, 9);
        Assert.Equal(-1, v.Y, 9);
    }

    [Fact]
    public void FromHeading_Is_A_Unit_Vector()
    {
        for (var h = 0.0; h < 2 * Math.PI; h += 0.37)
            Assert.Equal(1.0, Vec3.FromHeading(h).Length, 9);
    }

    [Fact]
    public void HeadingOf_RoundTrips_FromHeading()
    {
        // For any heading, the bearing of the resulting displacement is the same heading.
        foreach (var h in new[] { 0.0, 0.5, 1.2, Math.PI / 2, Math.PI, -0.7, -2.5 })
        {
            var v = Vec3.FromHeading(h);
            Assert.Equal(MathUtil.WrapAngle(h), MathUtil.WrapAngle(Vec3.HeadingOf(v)), 9);
        }
    }

    [Fact]
    public void HeadingOf_North_Is_Zero_And_East_Is_QuarterTurn()
    {
        Assert.Equal(0, Vec3.HeadingOf(new Vec3(0, 1, 0)), 9);
        Assert.Equal(Math.PI / 2, Vec3.HeadingOf(new Vec3(1, 0, 0)), 9);
        Assert.Equal(Math.PI, Vec3.HeadingOf(new Vec3(0, -1, 0)), 9);
        Assert.Equal(-Math.PI / 2, Vec3.HeadingOf(new Vec3(-1, 0, 0)), 9);
    }

    // --- Vec3: algebra -----------------------------------------------------------

    [Fact]
    public void Add_Subtract_Scale_Divide_Are_Componentwise()
    {
        var a = new Vec3(1, 2, 3);
        var b = new Vec3(4, 5, 6);

        var sum = a + b;
        Assert.Equal(5, sum.X, 9); Assert.Equal(7, sum.Y, 9); Assert.Equal(9, sum.Z, 9);

        var diff = b - a;
        Assert.Equal(3, diff.X, 9); Assert.Equal(3, diff.Y, 9); Assert.Equal(3, diff.Z, 9);

        var scaled = a * 2;
        Assert.Equal(2, scaled.X, 9); Assert.Equal(4, scaled.Y, 9); Assert.Equal(6, scaled.Z, 9);

        // Scalar on the left is the same as on the right.
        Assert.Equal(scaled.X, 2 * a.X, 9);

        var halved = b / 2;
        Assert.Equal(2, halved.X, 9); Assert.Equal(2.5, halved.Y, 9); Assert.Equal(3, halved.Z, 9);
    }

    [Fact]
    public void Length_Is_Euclidean()
    {
        Assert.Equal(5.0, new Vec3(3, 4, 0).Length, 9);
        Assert.Equal(0.0, Vec3.Zero.Length, 9);
        Assert.Equal(1.0, new Vec3(1, 1, 1).Length / Math.Sqrt(3), 9);
    }

    [Fact]
    public void Normalized_Scales_To_Unit_Length()
    {
        var n = new Vec3(3, 4, 0).Normalized;
        Assert.Equal(0.6, n.X, 9);
        Assert.Equal(0.8, n.Y, 9);
        Assert.Equal(1.0, n.Length, 9);
    }

    [Fact]
    public void Normalizing_The_Zero_Vector_Yields_Zero_Not_NaN()
    {
        var n = Vec3.Zero.Normalized;
        Assert.Equal(0, n.X, 9);
        Assert.Equal(0, n.Y, 9);
        Assert.Equal(0, n.Z, 9);
    }

    [Fact]
    public void Dot_Is_Orthogonality_And_Magnitude()
    {
        Assert.Equal(0, Vec3.Dot(new Vec3(1, 0, 0), new Vec3(0, 1, 0)), 9);
        Assert.Equal(13, Vec3.Dot(new Vec3(1, 2, 3), new Vec3(1, 3, 2)), 9);
        // Dot of a vector with itself is the squared length.
        var v = new Vec3(1, 2, 2);
        Assert.Equal(v.Length * v.Length, Vec3.Dot(v, v), 9);
    }

    // --- MathUtil ----------------------------------------------------------------

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(Math.PI, Math.PI)]          // +π stays +π (range is (-π, π])
    [InlineData(2 * Math.PI, 0.0)]          // full turn wraps to zero
    [InlineData(3 * Math.PI / 2, -Math.PI / 2)]
    [InlineData(-3 * Math.PI / 2, Math.PI / 2)]
    [InlineData(-Math.PI, Math.PI)]         // -π folds to +π
    [InlineData(10.0, 10.0 - 4 * Math.PI)]     // arbitrary large angle wraps into range
    public void WrapAngle_Folds_Into_Range(double input, double expected)
    {
        var w = MathUtil.WrapAngle(input);
        Assert.Equal(expected, w, 9);
        // And the result is always within (-π, π].
        Assert.True(w > -Math.PI - 1e-9 && w <= Math.PI + 1e-9, $"Wrapped angle {w} out of range");
    }

    [Theory]
    [InlineData(5.0, 0, 3, 3)]
    [InlineData(-1.0, 0, 3, 0)]
    [InlineData(2.0, 0, 3, 2)]
    [InlineData(0.0, -5, -1, -1)]
    public void Clamp_Bounds_The_Value(double v, double min, double max, double expected)
    {
        Assert.Equal(expected, MathUtil.Clamp(v, min, max), 9);
    }

    [Theory]
    [InlineData(0, 10, 0.5, 5)]
    [InlineData(0, 10, 0.0, 0)]
    [InlineData(0, 10, 1.0, 10)]
    [InlineData(0, 10, 2.0, 10)]   // t clamped to 1
    [InlineData(0, 10, -1.0, 0)]   // t clamped to 0
    public void Lerp_Interpolates_And_Clamps_T(double a, double b, double t, double expected)
    {
        Assert.Equal(expected, MathUtil.Lerp(a, b, t), 9);
    }
}

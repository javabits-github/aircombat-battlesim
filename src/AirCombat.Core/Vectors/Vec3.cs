using System.Globalization;

namespace AirCombat.Core.Vectors;

/// <summary>
/// 3D vector. X/Y are horizontal world coordinates (meters, +Y = north), Z is altitude.
/// Heading convention: 0 = north (+Y), increasing clockwise.
/// </summary>
public readonly struct Vec3
{
    /// <summary>Components: X = east, Y = north, Z = up (all meters).</summary>
    public readonly double X, Y, Z;

    /// <summary>Build a vector from its east, north, and up components.</summary>
    public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }

    /// <summary>The zero vector.</summary>
    public static Vec3 Zero => new(0, 0, 0);

    /// <summary>Invariant culture for the <see cref="ToString"/> formatting (T3.4(f)).</summary>
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Component-wise addition.</summary>
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    /// <summary>Component-wise subtraction.</summary>
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    /// <summary>Scale a vector by a scalar.</summary>
    public static Vec3 operator *(Vec3 v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    /// <summary>Scale a vector by a scalar.</summary>
    public static Vec3 operator *(double s, Vec3 v) => v * s;
    /// <summary>Divide a vector by a scalar.</summary>
    public static Vec3 operator /(Vec3 v, double s) => new(v.X / s, v.Y / s, v.Z / s);

    /// <summary>Euclidean length (magnitude) of the vector.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>
    /// A unit vector in the same direction. Returns <see cref="Zero"/> for a (near-)zero
    /// vector so callers can divide without a guard.
    /// </summary>
    public Vec3 Normalized
    {
        get
        {
            var l = Length;
            return l > 1e-9 ? this / l : Zero;
        }
    }

    /// <summary>Dot product of two vectors.</summary>
    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Horizontal unit vector for a heading (0 = north, clockwise positive).</summary>
    public static Vec3 FromHeading(double heading) => new(Math.Sin(heading), Math.Cos(heading), 0);

    /// <summary>Heading (radians) of a horizontal displacement, 0 = north, clockwise positive.</summary>
    public static double HeadingOf(Vec3 v) => Math.Atan2(v.X, v.Y);

    /// <summary>Fixed-point "(x,y,z)" string for logs and the HUD (invariant culture, so a
    /// comma-decimal machine renders the same string — T3.4(f)).</summary>
    public override string ToString() =>
        $"({X.ToString("F0", Inv)},{Y.ToString("F0", Inv)},{Z.ToString("F0", Inv)})";
}

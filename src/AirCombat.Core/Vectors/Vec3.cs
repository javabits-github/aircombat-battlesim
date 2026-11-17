namespace AirCombat.Core.Vectors;

/// <summary>
/// 3D vector. X/Y are horizontal world coordinates (meters, +Y = north), Z is altitude.
/// Heading convention: 0 = north (+Y), increasing clockwise.
/// </summary>
public readonly struct Vec3
{
    public readonly double X, Y, Z;

    public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }

    public static Vec3 Zero => new(0, 0, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    public static Vec3 operator *(double s, Vec3 v) => v * s;
    public static Vec3 operator /(Vec3 v, double s) => new(v.X / s, v.Y / s, v.Z / s);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public Vec3 Normalized
    {
        get
        {
            var l = Length;
            return l > 1e-9 ? this / l : Zero;
        }
    }

    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Horizontal unit vector for a heading (0 = north, clockwise positive).</summary>
    public static Vec3 FromHeading(double heading) => new(Math.Sin(heading), Math.Cos(heading), 0);

    /// <summary>Heading (radians) of a horizontal displacement, 0 = north, clockwise positive.</summary>
    public static double HeadingOf(Vec3 v) => Math.Atan2(v.X, v.Y);

    public override string ToString() => $"({X:F0},{Y:F0},{Z:F0})";
}

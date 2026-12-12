using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Small geometry shared by the weapon collaborators (J1/J2): the swept-proximity test's
/// point-to-segment distance and the angle between two unit directions (the gate's aspect
/// math).
/// </summary>
internal static class WeaponsGeometry
{
    internal static double PointToSegment(Vec3 p, Vec3 a, Vec3 b)
    {
        var ab = b - a;
        var t = MathUtil.Clamp(Vec3.Dot(p - a, ab) / Math.Max(1e-9, Vec3.Dot(ab, ab)), 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>The angle between two unit directions (rad).</summary>
    internal static double AngleBetween(Vec3 a, Vec3 b) =>
        Math.Acos(MathUtil.Clamp(Vec3.Dot(a, b), -1, 1));
}

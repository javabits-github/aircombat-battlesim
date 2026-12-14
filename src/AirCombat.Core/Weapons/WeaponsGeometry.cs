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

    /// <summary>
    /// F1: the seeker gimbal test - can the seeker track the target? The seeker is fixed
    /// on the missile's axis (boresight); it can only track while the target stays within
    /// the gimbal limit (look angle, <see cref="MissileType.GimbalLimit"/>) of that axis.
    /// A zero limit means no gimbal (the documented unlimited sentinel); a degenerate
    /// vector (a stalled missile, a coincident position) imposes no constraint.
    ///
    /// <para><b>The single policy source (the B1 lesson).</b> The live fly-out
    /// (<see cref="MissileGuidance"/>) and the gate's two-body prediction
    /// (<see cref="MissileIntercept"/>) both ask this one test, so the two can never
    /// disagree on the geometry that decides lock. The <i>consequence</i> of a lost lock
    /// differs by design (the live fly-out falls through to its midcourse/pitbull/coast
    /// machinery; the gate's IR missile flies straight - it models no datalink - while a
    /// radar-guided one keeps the predictor steer, the coarse stand-in for the launcher's
    /// midcourse picture), but the cone itself is one policy, one card.</para>
    /// </summary>
    /// <param name="missileAxis">The missile's axis (raw; normalized here) - the seeker boresight.</param>
    /// <param name="toTarget">The missile -> target direction (raw; normalized here).</param>
    /// <param name="gimbalLimit">The seeker's gimbal limit (rad, half-angle); 0 = unlimited.</param>
    /// <returns>true when the seeker can track the target (inside the cone, or no limit).</returns>
    internal static bool SeekerInGimbal(Vec3 missileAxis, Vec3 toTarget, double gimbalLimit)
    {
        if (gimbalLimit <= 0) return true; // no gimbal limit declared (the unlimited sentinel)
        var axisLen = missileAxis.Length;
        var targetLen = toTarget.Length;
        if (axisLen < 1e-9 || targetLen < 1e-9) return true; // a degenerate geometry: no constraint
        return AngleBetween(missileAxis / axisLen, toTarget / targetLen) <= gimbalLimit;
    }
}

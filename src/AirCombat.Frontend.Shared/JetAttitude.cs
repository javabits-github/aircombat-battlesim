using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The jet's attitude as an orthonormal basis (W6): the three axes every 3D view orients with -
/// the player jet's model (the W4 chase view), the cockpit camera's eye and sight line (W6's
/// first-person view), and (on iOS) the SceneKit node transforms (M5a/M5b). One derivation,
/// shared, so both frontends orient the jet the same way.
///
/// <para>The basis is built in sim space (X = east, Y = north, Z = up): the forward axis rides
/// heading (0 = north, clockwise) + pitch (+ = nose up) via <see
/// cref="ChaseCamera.ForwardFrom"/> - the single source for "where the nose points" - and the
/// level right wing is (cos h, -sin h, 0), up = right x forward (east x north = up at heading 0,
/// level). Roll (+ = right wing down, the sim's Bank + RollAttitude convention) rotates both the
/// right and up axes about the flight axis by Rodrigues' formula: right' = right cos r + (f x
/// right) sin r, and f x right = -up, so + roll swings the right wing toward -up - right wing
/// down, as the sim means it - while the canopy swings to the right. The right axis stays level
/// under pitch (the standard yaw-pitch convention); roll acts about the flight axis.</para>
/// </summary>
/// <param name="Right">The jet's right-wing axis (unit).</param>
/// <param name="Up">The jet's canopy-up axis (unit).</param>
/// <param name="Forward">The jet's nose axis (unit) - <see cref="ChaseCamera.ForwardFrom"/>.</param>
public readonly record struct JetBasis(Vec3 Right, Vec3 Up, Vec3 Forward);

/// <summary>
/// The jet's attitude math (W6): <see cref="JetBasis.FromAngles"/> lifts the W4 chase view's
/// orientation derivation into the shared library (the two-consumer rule - the iOS M5a/M5b views
/// need the identical basis). It also carries the corrected forward formula: the W4 local copy
/// had its Y and Z components swapped (level north flight pointed the nose straight up), fixed
/// here at the single source <see cref="ChaseCamera.ForwardFrom"/> both now ride.
/// </summary>
public static class JetAttitude
{
    /// <summary>
    /// The jet's attitude basis from heading + pitch + roll (radians; heading 0 = north,
    /// clockwise; pitch + = nose up; roll + = right wing down). Non-finite angles read as level
    /// north - a stalled window must never inject NaN into the picture.
    /// </summary>
    public static JetBasis FromAngles(double headingRad, double pitchRad, double rollRad)
    {
        var h = SafeAngle(headingRad);
        var p = SafeAngle(pitchRad);
        var r = SafeAngle(rollRad);

        var forward = ChaseCamera.ForwardFrom(h, p);
        var right = new Vec3(Math.Cos(h), -Math.Sin(h), 0.0);
        var up = Cross(right, forward);

        var cosRoll = Math.Cos(r);
        var sinRoll = Math.Sin(r);
        var rolledRight = right * cosRoll + Cross(forward, right) * sinRoll; // f x r = -up: the wing drops with + roll
        var rolledUp = up * cosRoll + Cross(forward, up) * sinRoll;

        return new JetBasis(rolledRight, rolledUp, forward);
    }

    private static Vec3 Cross(Vec3 a, Vec3 b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static double SafeAngle(double angle) => double.IsFinite(angle) ? angle : 0.0;
}
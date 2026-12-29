using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// A snapshot of the BFM (basic fighter maneuver) geometry and energy state between an
/// aircraft and a target reference (T2.5). It is the shared input to the closed-loop
/// flight control: the pursuit/lead/lag guidance, the energy-maneuver triggers (yo-yos,
/// scissors), and the guns tracking all decide from this state, so a maneuver fires only
/// when its geometry/energy condition actually holds.
///
/// <para><b>Honest sensing.</b> The target reference (the <c>targetPos</c>/<c>targetVel</c>
/// passed to <see cref="Of"/>) is the caller's *estimate* - a sensor contact's or a MAW's -
/// never the target's true state. The state is a pure function of its inputs (no RNG, no
/// sim access), so it is deterministic and unit-testable in isolation.</para>
/// </summary>
public readonly struct BfmState
{
    /// <summary>Slant range to the reference, m.</summary>
    public double Range { get; init; }

    /// <summary>
    /// Signed horizontal angle from own *heading* (the nose) to the line to the reference
    /// (rad, + = to the right, wrapped to (-π, π]). This is the turn-geometry angle: it
    /// tells the pilot which way to turn. (In this flight model the horizontal velocity
    /// always follows the heading - a coordinated turn - so it equals the horizontal part
    /// of <see cref="AngleOff"/>; the two differ only through the climb component.)
    /// </summary>
    public double Aspect { get; init; }

    /// <summary>
    /// The angle between own *velocity vector* (the energy vector, 3D) and the line to
    /// the reference (rad, 0..π): 0 = head-on, π/2 = beam, π = tail-chase. This is the
    /// classic BFM angle-off - the geometry that decides whether the pilot is gaining or
    /// losing the fight. It is unsigned: the turn direction comes from <see cref="Aspect"/>
    /// and the vertical from <see cref="Elevation"/>.
    /// </summary>
    public double AngleOff { get; init; }

    /// <summary>
    /// Signed angle from the horizontal plane up to the line to the reference (rad,
    /// + = above, - = below). The climb-geometry angle: it tells the pilot whether to
    /// climb or dive to meet the reference.
    /// </summary>
    public double Elevation { get; init; }

    /// <summary>
    /// Line-of-sight closing rate, m/s: the component of the relative velocity along the
    /// line to the reference, positive when closing, negative when the reference is
    /// fleeing faster than the approach.
    /// </summary>
    public double ClosingRate { get; init; }

    /// <summary>
    /// Cross-track rate, m/s: the component of the relative velocity perpendicular to the
    /// line of sight (in the horizontal plane), positive when the reference moves to the
    /// *right* of the line. Together with <see cref="ClosingRate"/> it sets the intercept
    /// lead angle (Atan2(cross-track, closing)) - how far ahead of the reference's current
    /// position the pilot must aim.
    /// </summary>
    public double CrossTrackRate { get; init; }

    /// <summary>Specific energy Ps = v^2/2 + g*h, J/kg (altitude above the origin).</summary>
    public double Ps { get; init; }

    /// <summary>The aircraft's corner speed at its current altitude, m/s (see <see cref="Aircraft.CornerSpeed"/>).</summary>
    public double CornerSpeed { get; init; }

    /// <summary>
    /// Specific energy above the corner state, J/kg: 1/2*(v^2 - v_corner^2) (at equal altitude
    /// the g*h terms cancel, so only the kinetic part matters). Positive = excess energy
    /// to spend on turns and energy maneuvers; negative = at or below the corner, where a
    /// hard turn would stall - the pilot must extend before it can turn hard.
    /// </summary>
    public double PsMargin { get; init; }

    /// <summary>Own heading at the snapshot (rad, 0 = north, clockwise). For exit rules
    /// that measure how far the aircraft itself has turned (repositioning).</summary>
    public double Heading { get; init; }

    /// <summary>Unwrapped cumulative roll at the snapshot (rad, signed). For exit rules
    /// that measure a completed 360° roll (the roll-based maneuvers).</summary>
    public double RollAccum { get; init; }

    /// <summary>
    /// Compute the BFM state of <paramref name="self"/> relative to a target reference.
    /// <paramref name="targetPos"/> / <paramref name="targetVel"/> are the caller's
    /// *estimates* of the target (a sensor contact's or a MAW's position/velocity) -
    /// honest sensing, never truth. Pure function of its inputs (no RNG) -> deterministic.
    /// </summary>
    public static BfmState Of(Aircraft self, Vec3 targetPos, Vec3 targetVel)
    {
        var toTarget = targetPos - self.Pos;
        var horiz = new Vec3(toTarget.X, toTarget.Y, 0);
        var hDist = horiz.Length;

        // Aspect: the signed horizontal angle from the nose to the line to the reference.
        // A (near-)zero horizontal offset has no bearing; fall back to the current heading
        // (zero aspect) so the angle stays well-defined right on top of the reference.
        var headingToTarget = hDist > 1e-6 ? Vec3.HeadingOf(horiz) : self.Heading;
        var aspect = MathUtil.WrapAngle(headingToTarget - self.Heading);

        // Angle-off: the full 3D angle between the velocity vector (the energy vector) and
        // the line to the reference. A (near-)zero velocity or range makes the angle
        // undefined; Acos of a clamped 0 dot product then yields π/2 (beam) - a neutral
        // value that neither turn nor climb logic can act on.
        var velDir = self.Velocity;
        var angleOff = Math.Acos(MathUtil.Clamp(
            Vec3.Dot(velDir.Normalized, toTarget.Normalized), -1.0, 1.0));

        // Elevation: the signed vertical angle to the reference (the climb decision).
        var elevation = Math.Atan2(toTarget.Z, Math.Max(1e-6, hDist));

        // Closing rate: the line-of-sight component of the relative velocity, positive
        // when closing (the relative velocity points *against* the line to the reference).
        var relVel = targetVel - self.Velocity;
        var closingRate = -Vec3.Dot(toTarget.Normalized, relVel);

        // Cross-track rate: the horizontal component of the relative velocity perpendicular
        // to the line of sight, + = the reference moving to the right of the line. The
        // line's right vector is the horizontal line direction rotated 90° clockwise
        // ((x, y) -> (y, -x): a northward line has east on its right). A (near-)vertical
        // line has no horizontal direction; fall back to the aircraft's own right vector
        // so the quantity stays well-defined directly above/below.
        var right = hDist > 1e-6
            ? new Vec3(horiz.Y / hDist, -horiz.X / hDist, 0)
            : Vec3.FromHeading(self.Heading + Math.PI / 2);
        var crossTrackRate = Vec3.Dot(relVel, right);

        // Specific energy: kinetic + potential (the BFM energy state).
        var v = self.Airspeed;
        var ps = 0.5 * v * v + FlightModel.G * self.Altitude;

        // The energy margin above the corner state. At equal altitude the g*h terms
        // cancel, so the margin is purely kinetic: 1/2*(v^2 - v_corner^2).
        var corner = self.CornerSpeed;
        var psMargin = 0.5 * (v * v - corner * corner);

        return new BfmState
        {
            Range = toTarget.Length,
            Aspect = aspect,
            AngleOff = angleOff,
            Elevation = elevation,
            ClosingRate = closingRate,
            CrossTrackRate = crossTrackRate,
            Ps = ps,
            CornerSpeed = corner,
            PsMargin = psMargin,
            Heading = self.Heading,
            RollAccum = self.RollAccum,
        };
    }
}

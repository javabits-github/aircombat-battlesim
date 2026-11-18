using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Shared movement helpers for units that steam/drive in a heading and reverse at the
/// map edge (surface ships and mobile ground vehicles).
/// </summary>
public static class Movement
{
    /// <summary>How close (m) to the map edge a unit reverses before crossing it.</summary>
    public const double EdgeMargin = 500.0;

    /// <summary>
    /// Advance a unit by one tick in its heading, reversing course if it would cross the
    /// map edge. Returns the new position and the (possibly reversed) heading.
    /// </summary>
    public static (Vec3 Pos, double Heading) StepWithEdgeReversal(
        Vec3 pos, double heading, double speed, double dt, BattleArea area)
    {
        var ahead = pos + Vec3.FromHeading(heading) * (speed * dt);
        if (ahead.X < EdgeMargin || ahead.X > area.Width - EdgeMargin ||
            ahead.Y < EdgeMargin || ahead.Y > area.Depth - EdgeMargin)
        {
            heading = MathUtil.WrapAngle(heading + Math.PI); // reverse at the edge
        }
        return (pos + Vec3.FromHeading(heading) * (speed * dt), heading);
    }
}

using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// A live gun projectile. A dynamic object that flies in a straight line from the
/// shooter toward its (led) aim point, with a short lifetime. Implements
/// <see cref="IEntity"/>. Replaces the old instant-hit gun model with real projectiles.
/// </summary>
public sealed class Bullet : IEntity
{
    /// <summary>Unique entity id (assigned by the simulation).</summary>
    public int Id { get; }
    /// <summary>Which side fired the round.</summary>
    public required Faction Faction { get; init; }

    /// <summary>The id of the aircraft that fired it.</summary>
    public required int LauncherId { get; init; }

    /// <summary>The intended target (may be null if the track was lost).</summary>
    public int? TargetId { get; set; }

    /// <summary>World position (meters).</summary>
    public Vec3 Pos { get; set; }
    /// <summary>Velocity vector (m/s).</summary>
    public Vec3 Vel { get; set; }

    /// <summary>Time since firing (seconds).</summary>
    public double Age { get; set; }

    /// <summary>Seconds before the round expires (range-limited).</summary>
    public double Lifetime { get; set; } = 2.0;

    /// <summary>
    /// The round's full damage. At resolution the damage is scaled by the marginal-hit
    /// factor (C2 - <see cref="GunPhysics.MarginalHitFactor"/>): full inside the lethal
    /// radius, tapering linearly to zero at the sweep edge.
    /// </summary>
    public double Damage { get; set; } = 0.01;

    /// <summary>Whether the round is still live (false once it hits or expires).</summary>
    public bool Alive { get; set; } = true;

    /// <summary>Create a bullet with the given id. The <c>required</c> properties are set in the object initializer.</summary>
    public Bullet(int id) => Id = id;

    // --- IEntity: the unified dynamic-object view -------------------------------

    /// <summary>A generated name (e.g. "GUN-0042").</summary>
    public string Name => $"GUN-{Id:D4}";

    /// <summary>Always <see cref="EntityKind.Bullet"/>.</summary>
    public EntityKind Kind => EntityKind.Bullet;

    /// <summary>Velocity vector (m/s).</summary>
    public Vec3 Velocity => Vel;

    /// <summary>Always 0 - a bullet does not roll.</summary>
    public double Roll => 0.0;

    /// <summary>Pitch (rad, + = nose up), derived from the velocity vector.</summary>
    public double Pitch
    {
        get
        {
            var hSpeed = Math.Sqrt(Vel.X * Vel.X + Vel.Y * Vel.Y);
            return Math.Atan2(Vel.Z, Math.Max(1.0, hSpeed));
        }
    }

    /// <summary>Heading (rad, 0 = north, clockwise) of the velocity vector.</summary>
    public double Yaw => Vec3.HeadingOf(Vel);

    /// <summary>1 while live, 0 once hit or expired.</summary>
    public double Integrity => Alive ? 1.0 : 0.0;

    /// <summary>Speed (m/s).</summary>
    public double Airspeed => Vel.Length;

    /// <summary>Always 1 g - a bullet does not pull G.</summary>
    public double LoadFactor => 1.0;

    /// <summary>Always 0 - a bullet has no angle of attack.</summary>
    public double AngleOfAttack => 0.0;

    /// <summary>A gun round has no propellant after leaving the barrel.</summary>
    public double Fuel => 0.0;

    /// <summary>Always <see cref="RadarState.Off"/> - a gun round has no radar.</summary>
    public RadarState RadarState => RadarState.Off;
}

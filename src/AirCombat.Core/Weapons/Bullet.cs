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
    public int Id { get; }
    public required Faction Faction { get; init; }

    /// <summary>The id of the aircraft that fired it.</summary>
    public required int LauncherId { get; init; }

    /// <summary>The intended target (may be null if the track was lost).</summary>
    public int? TargetId { get; set; }

    public Vec3 Pos { get; set; }
    public Vec3 Vel { get; set; }

    public double Age { get; set; }

    /// <summary>Seconds before the round expires (range-limited).</summary>
    public double Lifetime { get; set; } = 2.0;

    /// <summary>Damage dealt on a direct hit.</summary>
    public double Damage { get; set; } = 0.01;

    public bool Alive { get; set; } = true;

    public Bullet(int id) => Id = id;

    // --- IEntity: the unified dynamic-object view -------------------------------

    public string Name => $"GUN-{Id:D4}";

    public EntityKind Kind => EntityKind.Bullet;

    public Vec3 Velocity => Vel;

    public double Roll => 0.0;

    public double Pitch
    {
        get
        {
            var hSpeed = Math.Sqrt(Vel.X * Vel.X + Vel.Y * Vel.Y);
            return Math.Atan2(Vel.Z, Math.Max(1.0, hSpeed));
        }
    }

    public double Yaw => Vec3.HeadingOf(Vel);

    public double Integrity => Alive ? 1.0 : 0.0;

    public double Airspeed => Vel.Length;

    public double LoadFactor => 1.0;

    public double AngleOfAttack => 0.0;

    /// <summary>A gun round has no propellant after leaving the barrel.</summary>
    public double Fuel => 0.0;

    public RadarState RadarState => RadarState.Off;
}

using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// A surface ship. A dynamic object that steams across the map at a constant speed in
/// its heading, turning around at the map edge. Implements <see cref="IEntity"/> so it
/// is a first-class member of the battle (position, attitude, fuel, health).
/// </summary>
public sealed class Ship : IEntity
{
    public int Id { get; }
    public required string Name { get; init; }
    public required Faction Faction { get; init; }

    public Vec3 Pos { get; set; }

    /// <summary>Heading (rad, 0 = north, clockwise).</summary>
    public double Heading { get; set; }

    /// <summary>Maximum speed in m/s (~knots × 0.514).</summary>
    public double MaxSpeed { get; init; } = 15.0;

    /// <summary>Current speed in m/s.</summary>
    public double Speed { get; set; }

    // Ships are invincible in the current model: both weapon resolvers only look up
    // GetAircraft, so nothing can damage or sink a ship. Expose Alive/Integrity as
    // constants rather than mutable state that implies a health bar that can never
    // drop. (Resolving missiles/bullets against ships is a "Later" feature; until then
    // the model must not over-promise.)
    public bool Alive => true;

    /// <summary>Hull integrity — always 1 (ships are invincible; see <see cref="Alive"/>).</summary>
    public double Integrity => 1.0;

    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; init; } = 100_000;

    /// <summary>Remaining fuel in kg (set in the object initializer).</summary>
    public double Fuel { get; set; }

    /// <summary>Fuel burn in kg/s while under way.</summary>
    public double FuelBurn { get; init; } = 5.0;

    /// <summary>State of the ship's own radar.</summary>
    public RadarState RadarState { get; set; } = RadarState.Off;

    public Ship(int id) => Id = id;

    // --- IEntity: the unified dynamic-object view -------------------------------

    public EntityKind Kind => EntityKind.Ship;

    public Vec3 Velocity => Vec3.FromHeading(Heading) * Speed;

    public double Roll => 0.0;

    public double Pitch => 0.0;

    public double Yaw => Heading;

    public double Airspeed => Speed;

    public double LoadFactor => 1.0;

    public double AngleOfAttack => 0.0;

    /// <summary>Steam in the current heading; turn around at the map edge.</summary>
    public void Update(BattleSimulation sim, double dt)
    {
        if (!Alive) return;
        if (Fuel <= 0) { Speed = 0; return; }

        Speed = MaxSpeed;
        var margin = 500.0;
        var ahead = Pos + Vec3.FromHeading(Heading) * (Speed * dt);
        if (ahead.X < margin || ahead.X > sim.Area.Width - margin ||
            ahead.Y < margin || ahead.Y > sim.Area.Depth - margin)
        {
            Heading = MathUtil.WrapAngle(Heading + Math.PI); // reverse at the edge
        }
        Pos = Pos + Vec3.FromHeading(Heading) * (Speed * dt);
        Fuel = Math.Max(0, Fuel - FuelBurn * dt);
    }
}

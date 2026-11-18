using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;
using AirCombat.Core.Sensors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Ground;

/// <summary>
/// A ground asset belonging to a faction. Implements <see cref="IEntity"/>. A unit with
/// <see cref="MaxSpeed"/> &gt; 0 is a mobile <b>ground vehicle</b>; one with MaxSpeed 0
/// is a fixed <b>ground station</b> (radar, SAM site).
/// </summary>
public abstract class GroundUnit : IEntity
{
    public int Id { get; }
    public required string Name { get; init; }
    public required Faction Faction { get; init; }
    public Vec3 Position { get; set; }
    public bool Alive { get; set; } = true;

    /// <summary>Maximum ground speed in m/s. 0 = fixed station; &gt;0 = mobile vehicle.</summary>
    public double MaxSpeed { get; init; }

    /// <summary>Current ground speed in m/s.</summary>
    public double Speed { get; set; }

    /// <summary>Heading (rad, 0 = north, clockwise).</summary>
    public double Heading { get; set; }

    /// <summary>Structural integrity, 1 = pristine, 0 = destroyed.</summary>
    public double Integrity { get; set; } = 1.0;

    /// <summary>Fuel capacity in kg (for mobile units).</summary>
    public double FuelCapacity { get; init; } = 800;

    /// <summary>Remaining fuel in kg (for mobile units).</summary>
    public double Fuel { get; set; }

    /// <summary>Fuel burn in kg/s while moving.</summary>
    public double FuelBurn { get; init; } = 0.5;

    /// <summary>State of the unit's radar (radars / SAM fire-control).</summary>
    public RadarState RadarState { get; set; } = RadarState.Off;

    /// <summary>
    /// Height of the unit's sensor/launcher above the ground in meters (X2). A plain
    /// vehicle has none (0); a radar or SAM site lifts its dish/launcher this far above
    /// the surface. The unit's <see cref="Position"/> Z is kept at terrain + this height.
    /// </summary>
    public virtual double AntennaHeight => 0.0;

    protected GroundUnit(int id) => Id = id;
    // Note: Fuel is set in the object initializer (FuelCapacity is an init property,
    // assigned after the ctor body runs, so it cannot be read here).

    // --- IEntity: the unified dynamic-object view -------------------------------

    public EntityKind Kind => MaxSpeed > 0 ? EntityKind.GroundVehicle : EntityKind.GroundStation;

    public Vec3 Pos => Position;

    public Vec3 Velocity => Vec3.FromHeading(Heading) * Speed;

    public double Roll => 0.0;

    public double Pitch => 0.0;

    public double Yaw => Heading;

    public double Airspeed => Speed;

    public double LoadFactor => 1.0;

    public double AngleOfAttack => 0.0;

    /// <summary>
    /// Advance the unit by one tick. Mobile units drive at their max speed in their
    /// current heading and turn around at the map edge; fixed stations do not move.
    /// Every live unit (mobile or fixed) snaps its Z to the terrain each tick (X2).
    /// </summary>
    public virtual void Update(BattleSimulation sim, double dt)
    {
        if (!Alive) return;

        if (MaxSpeed > 0)
        {
            if (Fuel <= 0)
            {
                Speed = 0;
            }
            else
            {
                Speed = MaxSpeed;
                (Position, Heading) = Movement.StepWithEdgeReversal(Position, Heading, Speed, dt, sim.Area);
                Fuel = Math.Max(0, Fuel - FuelBurn * dt);
            }
        }

        // X2: keep the unit on the ground — snap Z to the terrain surface + antenna
        // height. Without this a unit placed at Z=0 stays at sea level over a mountain,
        // so the ground-sensor LOS starts inside the ground and the radar sees nothing.
        SyncToTerrain(sim);
    }

    /// <summary>
    /// Snap the unit's Z to the terrain surface plus its <see cref="AntennaHeight"/> (X2).
    /// A ground unit sits on the ground, so its elevation follows the terrain; the antenna
    /// height lifts the sensor (radar dish / missile launcher) above the surface. Called
    /// each tick and at setup so the Z is correct from the first sensor pass.
    /// </summary>
    public void SyncToTerrain(BattleSimulation sim)
    {
        Position = new Vec3(Position.X, Position.Y,
            sim.Area.Terrain.HeightAt(Position.X, Position.Y) + AntennaHeight);
    }
}

/// <summary>
/// A ground early-warning radar. Detects enemy aircraft (range, radar horizon, terrain
/// line-of-sight, stealth, weather, jamming) and feeds the faction's shared picture.
/// </summary>
public sealed class GroundRadar : GroundUnit
{
    /// <summary>Maximum detection range in m (for a conventional target).</summary>
    public double Range { get; init; } = 80_000;

    /// <summary>Antenna elevation above ground in m (affects the radar horizon).</summary>
    public double Height { get; init; } = 100;

    /// <summary>The radar dish is the sensor, lifted <see cref="Height"/> above the ground.</summary>
    public override double AntennaHeight => Height;

    /// <summary>Current detections (populated by the ground sensor system).</summary>
    public List<Contact> Contacts { get; } = new();

    public GroundRadar(int id) : base(id) { }
}

/// <summary>
/// A surface-to-air missile site: an integrated fire-control radar plus a missile
/// battery with limited ammo and a reload time. Selects targets from the faction's
/// shared ground picture and launches when a target enters the launch envelope.
/// </summary>
public sealed class SamSite : GroundUnit
{
    public MissileType Missile { get; }
    public int MaxMissiles { get; }
    public int Missiles { get; private set; }

    /// <summary>Fire-control radar range in m.</summary>
    public double RadarRange { get; init; } = 45_000;

    /// <summary>Site elevation in m.</summary>
    public double Height { get; init; } = 50;

    /// <summary>The fire-control radar / launcher is the sensor, lifted <see cref="Height"/> above the ground.</summary>
    public override double AntennaHeight => Height;

    /// <summary>Seconds to reload one missile.</summary>
    public double ReloadTime { get; init; } = 90;

    public double ReloadTimer { get; private set; }
    public double Reaction { get; private set; }
    public int? TargetId { get; private set; }

    /// <summary>Fire-control radar contacts (populated by the ground sensor system).</summary>
    public List<Contact> Contacts { get; } = new();

    public SamSite(int id, MissileType missile, int maxMissiles) : base(id)
    {
        Missile = missile;
        MaxMissiles = maxMissiles;
        Missiles = maxMissiles;
    }

    /// <summary>Advance the SAM site by one tick: move (if mobile) + SAM AI.</summary>
    public override void Update(BattleSimulation sim, double dt)
    {
        if (!Alive) return;
        base.Update(sim, dt); // drives the launcher if it is a mobile vehicle

        // Reload.
        if (Missiles < MaxMissiles)
        {
            ReloadTimer += dt;
            if (ReloadTimer >= ReloadTime)
            {
                ReloadTimer = 0;
                Missiles++;
            }
        }

        var picture = sim.GroundPicture(Faction);

        // Keep the current target if it is still valid, otherwise re-select. The envelope
        // check uses the fire-control radar's *estimated* position (the contact), not the
        // target's true state — the honest-sensing rule (the air path gates on
        // Contact.EstimatedPosition too). A target whose track is lost (no contact) or that
        // has left the envelope per the estimate is dropped and re-selected.
        var current = TargetId.HasValue ? picture.FirstOrDefault(c => c.TargetId == TargetId.Value) : null;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        if (target is not { Alive: true } || current is null || !InEnvelope(current.EstimatedPosition))
            TargetId = SelectTarget(picture, sim);

        // Launch.
        if (Reaction > 0) Reaction -= dt;
        if (TargetId.HasValue && Missiles > 0 && Reaction <= 0)
        {
            var contact = picture.FirstOrDefault(c => c.TargetId == TargetId.Value);
            if (contact is not null && InEnvelope(contact.EstimatedPosition) && sim.Weapons.TryLaunchSam(this, contact))
            {
                Missiles--;
                Reaction = 3.0;
            }
        }
    }

    /// <summary>
    /// Whether an *estimated* target position is inside the launch envelope. The SAM acts on
    /// its fire-control radar's *estimated* position (range + altitude), not the target's true
    /// state — the honest-sensing rule (the air path gates on <c>Contact.EstimatedPosition</c> too).
    /// </summary>
    private bool InEnvelope(Vec3 estPos)
    {
        var dist = (estPos - Position).Length;
        return dist < Missile.LaunchRange && estPos.Z > 50 && estPos.Z < 25_000;
    }

    private int? SelectTarget(List<Contact> picture, BattleSimulation sim)
    {
        Contact? best = null;
        foreach (var c in picture)
        {
            var t = sim.GetAircraft(c.TargetId);
            if (t is not { Alive: true } || t.Faction == Faction) continue;
            if (!InEnvelope(c.EstimatedPosition)) continue; // gate on the radar estimate, not truth
            if (best == null || c.Range < best.Range) best = c;
        }
        return best?.TargetId;
    }
}

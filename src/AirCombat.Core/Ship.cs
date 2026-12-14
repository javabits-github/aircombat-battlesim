using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// A surface ship. A dynamic object that steams across the map at a constant speed in
/// its heading, turning around at the map edge. Implements <see cref="IEntity"/> so it
/// is a first-class member of the battle (position, attitude, fuel, health).
///
/// <para><b>I2 - damageable, armed ships.</b> The M9 era (ships invincible by design)
/// is over: a ship now carries structural <see cref="Integrity"/> like every other
/// entity, weapons resolve against it (the anti-ship path in <c>Lethality</c>), and
/// crossing zero sinks it (a <see cref="SimEventType.Sunk"/> event naming the ship and
/// its killer). The ship also fights back - an <b>area defence</b>: its own radar feeds
/// its own contacts list (the <c>GroundSensorSystem</c> ship-emitter loop, on the SAM
/// site's pattern) and it launches SAMs at aircraft inside its envelope, so a strike
/// over a defended coast has a cost. A ship is <i>not</i> a point-defence platform
/// against its own inbound missiles (documented: the SAM is an area weapon against
/// aircraft, not a gun-mount interception model). An unarmed ship stays dark
/// (<see cref="RadarState"/> stays <see cref="RadarState.Off"/>) - no picture, no RNG
/// draws, no behaviour change: the M9-era ships are untouched.</para>
///
/// <para>The structural channel only (unlike an aircraft's I1 subsystems): a ship has
/// one damage state - there is no engine/radar/controls/pilot split on a hull. Damage
/// is a straight integrity subtraction with the same wound semantics as a ground unit
/// (0.5-0.9 per hit outside the lethal radius; a hit inside it sinks the ship - the
/// warhead's anti-ship effect). The fuel/steam model is unchanged.</para>
/// </summary>
public sealed class Ship : IEntity
{
    /// <summary>Unique entity id (assigned by the simulation).</summary>
    public int Id { get; }
    /// <summary>Ship name (e.g. "Blue Frigate").</summary>
    public required string Name { get; init; }
    /// <summary>Which side this ship belongs to.</summary>
    public required Faction Faction { get; init; }

    /// <summary>World position (meters; Z = 0 for a surface ship).</summary>
    public Vec3 Pos { get; set; }

    /// <summary>Heading (rad, 0 = north, clockwise).</summary>
    public double Heading { get; set; }

    /// <summary>Maximum speed in m/s (~knots x 0.514).</summary>
    public double MaxSpeed { get; init; } = 15.0;

    /// <summary>Current speed in m/s.</summary>
    public double Speed { get; set; }

    // I2: ships are damageable. Integrity is the structural channel (1 = pristine,
    // 0 = sunk); Alive is derived from it - one source of truth, no health bar that
    // cannot drop. The sink happens in the weapons step (Lethality.SinkShip), which
    // raises the Sunk event.
    /// <summary>Whether the ship is still afloat (Integrity &gt; 0).</summary>
    public bool Alive => Integrity > 0;

    /// <summary>Structural integrity - 1 = pristine, 0 = sunk (I2; was a constant).</summary>
    public double Integrity { get; set; } = 1.0;

    /// <summary>Radar cross-section (m^2) - the surface return a ship presents (I2).</summary>
    public double Rcs { get; init; } = 5_000;

    /// <summary>
    /// Mast height above the waterline (m) - the fire-control radar antenna's height,
    /// which the radar-horizon term uses (I2: a surface radar's reach to low targets is
    /// horizon-limited exactly like a ground radar's; a frigate's mast is ~20-30 m).
    /// </summary>
    public double MastHeight { get; init; } = 25.0;

    /// <summary>
    /// State of the ship's own radar (I2: the area-defence runs it). Default
    /// <see cref="RadarState.Off"/> - an unarmed ship stays dark, exactly as the M9-era
    /// ship was (no RNG draws, no picture): the armed ships' scenario wiring switches
    /// this on, and a hit on the hull knocks it dark again (
    /// <c>Lethality.SinkShip</c>).
    /// </summary>
    public RadarState RadarState { get; set; } = RadarState.Off;

    /// <summary>The SAM the ship launches for area defence (I2), or null if unarmed.</summary>
    public MissileType? Sam { get; init; }

    /// <summary>How many area-defence SAMs the ship holds (its full load).</summary>
    public int MaxMissiles { get; init; }

    /// <summary>Area-defence SAMs currently loaded (decrements on launch, reloads over time).</summary>
    public int Missiles { get; private set; }

    /// <summary>Fire-control radar range in m (the area-defence picture, I2).</summary>
    public double RadarRange { get; init; } = 70_000;

    /// <summary>Seconds to reload one area-defence SAM.</summary>
    public double ReloadTime { get; init; } = 60;

    /// <summary>Seconds accumulated toward reloading the next SAM.</summary>
    public double ReloadTimer { get; private set; }

    /// <summary>Reaction cooldown (s) after a launch before the ship can fire again.</summary>
    public double Reaction { get; private set; }

    /// <summary>The id of the aircraft currently targeted by the area defence, or null.</summary>
    public int? TargetId { get; private set; }

    /// <summary>Fire-control radar contacts (populated by the ground sensor system, I2).</summary>
    public List<Sensors.Contact> Contacts { get; } = new();

    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; init; } = 100_000;

    /// <summary>Remaining fuel in kg (set in the object initializer).</summary>
    public double Fuel { get; set; }

    /// <summary>Fuel burn in kg/s while under way.</summary>
    public double FuelBurn { get; init; } = 5.0;

    /// <summary>
    /// Create a ship with the given id. The <c>required</c> properties are set in the
    /// object initializer. <paramref name="samMagazine"/> (I2) loads the area-defence
    /// magazine at construction (0 = unarmed - the M9-era ship); the scenario wiring owns
    /// the armed-ness decision (it also switches the fire-control radar on -
    /// <see cref="RadarState"/>).
    /// </summary>
    public Ship(int id, int samMagazine = 0)
    {
        Id = id;
        Missiles = samMagazine;
    }

    // --- IEntity: the unified dynamic-object view -------------------------------

    /// <summary>Always <see cref="EntityKind.Ship"/>.</summary>
    public EntityKind Kind => EntityKind.Ship;

    /// <summary>Velocity vector (m/s) in the current heading.</summary>
    public Vec3 Velocity => Vec3.FromHeading(Heading) * Speed;

    /// <summary>Always 0 - a ship stays level.</summary>
    public double Roll => 0.0;

    /// <summary>Always 0 - a ship stays level.</summary>
    public double Pitch => 0.0;

    /// <summary>The ship's heading (rad, 0 = north, clockwise).</summary>
    public double Yaw => Heading;

    /// <summary>Speed through the water (m/s).</summary>
    public double Airspeed => Speed;

    /// <summary>Always 1 g - a ship does not pull G.</summary>
    public double LoadFactor => 1.0;

    /// <summary>Always 0 - a ship has no angle of attack.</summary>
    public double AngleOfAttack => 0.0;

    /// <summary>
    /// Advance the ship by one tick: steam (if it has fuel and is afloat) + the
    /// area-defence AI (I2 - reload, target selection, launch; the SAM site's pattern).
    /// </summary>
    public void Update(BattleSimulation sim, double dt)
    {
        if (!Alive) return;

        if (Fuel <= 0) { Speed = 0; }
        else
        {
            Speed = MaxSpeed;
            (Pos, Heading) = Movement.StepWithEdgeReversal(Pos, Heading, Speed, dt, sim.Area);
            Fuel = Math.Max(0, Fuel - FuelBurn * dt);
        }

        UpdateAirDefence(sim, dt);
    }

    // --- I2: the area defence (the SAM site's pattern, on a hull) ----------------

    /// <summary>
    /// The area-defence step (I2): reload the magazine, keep or re-select the current
    /// target from the ship's <b>own</b> contacts list (fed by the GroundSensorSystem's
    /// ship-emitter loop - the ship's radar picture, exactly like a SAM site's own
    /// contacts), and launch a SAM when a target is in envelope. The envelope and target
    /// selection gate on the fire-control radar's <i>estimated</i> position (the
    /// contact), never the target's true state - the honest-sensing rule the SAM site
    /// and the air path both carry. A sunken ship does not run this (the
    /// <see cref="Update"/> guard); a radar-dead ship sees nothing (the picture is
    /// empty when <see cref="RadarState"/> is <see cref="RadarState.Off"/> - the
    /// sensor system's ship loop only feeds contacts to a radar-on, armed ship).
    /// </summary>
    private void UpdateAirDefence(BattleSimulation sim, double dt)
    {
        if (Sam is null) return; // unarmed - no area defence
        if (RadarState == RadarState.Off) return; // radar dead - no picture, no shots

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

        var picture = Contacts;

        // Keep the current target if it is still valid, otherwise re-select.
        var current = TargetId.HasValue ? picture.FirstOrDefault(c => c.TargetId == TargetId.Value) : null;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        if (target is not { Alive: true } || current is null || !InEnvelope(current.EstimatedPosition))
            TargetId = SelectTarget(picture, sim);

        // Launch.
        if (Reaction > 0) Reaction -= dt;
        if (TargetId.HasValue && Missiles > 0 && Reaction <= 0)
        {
            var contact = picture.FirstOrDefault(c => c.TargetId == TargetId.Value);
            if (contact is not null && InEnvelope(contact.EstimatedPosition) && sim.Weapons.TryLaunchSamFromShip(this, contact))
            {
                Missiles--;
                Reaction = 3.0;
            }
        }
    }

    /// <summary>
    /// Whether an <i>estimated</i> target position is inside the launch envelope: the
    /// SAM's launch range, above the sea-skim floor (the SAM must climb to the target)
    /// and below the service ceiling. Same shape as the SAM site's gate.
    /// </summary>
    private bool InEnvelope(Vec3 estPos)
    {
        if (Sam is not { } missile) return false;
        var dist = (estPos - Pos).Length;
        return dist < missile.LaunchRange && estPos.Z > 50 && estPos.Z < 25_000;
    }

    private int? SelectTarget(List<Sensors.Contact> picture, BattleSimulation sim)
    {
        Sensors.Contact? best = null;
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

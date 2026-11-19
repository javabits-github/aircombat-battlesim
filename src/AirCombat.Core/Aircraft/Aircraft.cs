using AirCombat.Core;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;
using AirCombat.Core.Sensors;

namespace AirCombat.Core.Air;

public enum Faction { Blue, Red }

/// <summary>
/// A single aircraft: kinematic state + performance + damage.
/// The pilot (AI) writes the control commands each tick; the flight model integrates them.
/// Implements <see cref="IEntity"/> so it is a first-class dynamic object.
/// </summary>
public sealed class Aircraft : IEntity
{
    public int Id { get; }
    public required string Callsign { get; init; }
    public required Faction Faction { get; init; }
    public required AircraftModel Model { get; init; }
    public required Loadout Loadout { get; init; }

    public Vec3 Pos { get; set; }
    /// <summary>Position at the start of the last physics step (for swept-path tests).</summary>
    public Vec3 PrevPos { get; set; }
    public double Heading { get; set; }        // rad, 0 = north, clockwise
    public double Speed { get; set; }          // horizontal speed, m/s
    public double ClimbRate { get; set; }      // m/s (negative = descending)
    public double Bank { get; set; }           // rad, + = right (the coordinated-turn bank)
    /// <summary>
    /// The maneuver roll attitude (rad, 0 = wings level, ±π = inverted), integrated by the
    /// flight model from the pilot's <c>RollCommand</c>. This is the rotation around the
    /// longitudinal axis used by roll-based combat maneuvers (barrel rolls, splits,
    /// immelmanns); it is distinct from <see cref="Bank"/> (the sustained coordinated-turn
    /// bank that drives the yaw). See <see cref="FlightModel.Step"/>.
    /// </summary>
    public double RollAttitude { get; set; }
    public double Throttle { get; set; } = 0.8;
    public bool Afterburner { get; set; }
    public double Fuel { get; set; }
    public double Integrity { get; set; } = 1.0;   // 1 = pristine, 0 = destroyed
    public bool Alive { get; set; } = true;
    public bool EngineOn { get; set; } = true;

    /// <summary>Pilot skill 0..1: affects reaction time, aim accuracy, evasion, countermeasures.</summary>
    public double Skill { get; set; } = 0.5;

    /// <summary>Contacts from this aircraft's own sensors (before data-link sharing).</summary>
    public List<Sensors.Contact> OwnContacts { get; set; } = new();

    /// <summary>
    /// The full sensor picture the pilot acts on: own contacts plus any shared via
    /// data link from allies.
    /// </summary>
    public List<Sensors.Contact> Contacts { get; set; } = new();

    public double Altitude => Pos.Z;

    /// <summary>Total airspeed (horizontal + vertical), m/s.</summary>
    public double Airspeed => Math.Sqrt(Speed * Speed + ClimbRate * ClimbRate);

    /// <summary>Current load factor derived from bank, in g.</summary>
    public double LoadFactor => 1.0 / Math.Cos(Bank);

    // --- IEntity: the unified dynamic-object view -------------------------------

    public EntityKind Kind => EntityKind.Aircraft;

    /// <summary>The callsign is the entity's name.</summary>
    public string Name => Callsign;

    /// <summary>
    /// Velocity vector (m/s): horizontal from heading/speed + vertical from climb.
    /// This is <b>air-relative</b> (no wind): the flight model integrates wind into
    /// <see cref="Pos"/> separately, so the ground-relative velocity is this plus the
    /// wind vector. The TacView exporter reports this air-relative velocity (L19).
    /// </summary>
    public Vec3 Velocity => Vec3.FromHeading(Heading) * Speed + new Vec3(0, 0, ClimbRate);

    /// <summary>
    /// Roll — the total roll attitude (rad, + = right wing down): the coordinated-turn
    /// <see cref="Bank"/> plus the maneuver <see cref="RollAttitude"/>, wrapped to (-π, π].
    /// With no maneuver roll (the common case) this is just the bank, as before.
    /// </summary>
    public double Roll => MathUtil.WrapAngle(Bank + RollAttitude);

    /// <summary>Pitch (rad, + = nose up), derived from the flight-path angle.</summary>
    public double Pitch => Math.Atan2(ClimbRate, Math.Max(1.0, Speed));

    /// <summary>Yaw — the aircraft's heading (rad, 0 = north, clockwise).</summary>
    public double Yaw => Heading;

    /// <summary>Angle of attack (rad); updated by the flight model each step.</summary>
    public double AngleOfAttack { get; set; }

    /// <summary>State of the aircraft's own radar; updated by the sensor system.</summary>
    public RadarState RadarState { get; set; } = RadarState.Search;

    public Aircraft(int id) => Id = id;
    // Note: Fuel is set in the object initializer (Model is a required init property,
    // assigned after the ctor body runs, so it cannot be read here).

    /// <summary>Effective max G after damage.</summary>
    public double EffectiveMaxG => Model.MaxG * (0.45 + 0.55 * Integrity);

    /// <summary>
    /// Maximum <b>sustained</b> turn rate (rad/s) at the current airspeed: the yaw rate
    /// achievable while holding the G-limited bank. Free except for the induced-drag
    /// energy bleed of holding the turn.
    /// </summary>
    public double SustainedTurnRate
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var maxBank = Math.Acos(1.0 / Math.Max(1.01, EffectiveMaxG));
            return FlightModel.G * Math.Tan(maxBank) / v;
        }
    }

    /// <summary>Sustained turn radius (m) at the current airspeed: v² / (g·tan(bank)).</summary>
    public double SustainedTurnRadius
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var maxBank = Math.Acos(1.0 / Math.Max(1.01, EffectiveMaxG));
            return v * v / (FlightModel.G * Math.Tan(maxBank));
        }
    }

    /// <summary>
    /// Maximum <b>instantaneous</b> turn rate (rad/s): a transient bank beyond the
    /// sustained G-limit, bought with excess energy. Faster than the sustained rate but
    /// bleeds speed and altitude hard (see <see cref="FlightModel.Step"/>).
    /// </summary>
    public double InstantaneousTurnRate
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var hardG = Math.Min(EffectiveMaxG * 1.8, 13.0);
            var hardBank = Math.Acos(1.0 / Math.Max(1.01, hardG));
            return FlightModel.G * Math.Tan(hardBank) / v;
        }
    }

    /// <summary>Instantaneous turn radius (m) at the current airspeed.</summary>
    public double InstantaneousTurnRadius
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var hardG = Math.Min(EffectiveMaxG * 1.8, 13.0);
            var hardBank = Math.Acos(1.0 / Math.Max(1.01, hardG));
            return v * v / (FlightModel.G * Math.Tan(hardBank));
        }
    }

    /// <summary>
    /// Effective thrust after damage. <paramref name="densityRatio"/> is the local air
    /// density relative to standard sea level (weather/altitude already folded in).
    /// </summary>
    public double EffectiveThrust(bool afterburner, double densityRatio)
    {
        var baseThrust = afterburner ? Model.MaxThrust : Model.MilitaryThrust;
        var densityFactor = Math.Sqrt(Math.Max(0.0, densityRatio));
        var damageFactor = 0.35 + 0.65 * Integrity;
        return baseThrust * Throttle * densityFactor * damageFactor;
    }

    public double DistanceTo(Vec3 other) => (Pos - other).Length;

    public double DistanceTo(Aircraft other) => DistanceTo(other.Pos);

    /// <summary>
    /// Angle (rad, -π..π) between our nose and the target as seen from us.
    /// 0 = dead ahead, ±π = dead behind.
    /// </summary>
    public double AspectTo(Aircraft target)
    {
        var toTarget = Vec3.HeadingOf(target.Pos - Pos);
        return MathUtil.WrapAngle(toTarget - Heading);
    }
}

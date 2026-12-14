using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Entities;

/// <summary>The kind of dynamic object an <see cref="IEntity"/> represents.</summary>
public enum EntityKind
{
    /// <summary>A fixed-wing aircraft.</summary>
    Aircraft,
    /// <summary>A mobile ground vehicle (e.g. a mobile SAM launcher).</summary>
    GroundVehicle,
    /// <summary>A surface ship.</summary>
    Ship,
    /// <summary>A missile in flight.</summary>
    Missile,
    /// <summary>A gun bullet in flight.</summary>
    Bullet,

    /// <summary>A fixed (non-mobile) ground asset such as a radar or SAM site.</summary>
    GroundStation,
}

/// <summary>
/// The state of an entity's own radar / guidance radar.
///  - <see cref="Off"/>: not transmitting (no radar, or shut down).
///  - <see cref="Search"/>: sweeping for contacts.
///  - <see cref="Track"/>: has a track on a target.
/// For a radar-guided missile this is its guidance mode (coast vs active seek).
/// </summary>
public enum RadarState
{
    /// <summary>Not transmitting (no radar, or shut down).</summary>
    Off,
    /// <summary>Sweeping for contacts.</summary>
    Search,
    /// <summary>Has a track on a target.</summary>
    Track,
}

/// <summary>
/// The unified contract every dynamic object in the battle implements: aircraft,
/// ground vehicles, ships, missiles and bullets. It exposes the identity, geographic
/// position, attitude and performance/status metrics that any consumer (the terminal
/// HUD, the TacView exporter, a future 3D front-end) needs, independent of the
/// object's specific type.
///
/// All angles are radians. Heading convention: 0 = north, increasing clockwise.
/// </summary>
public interface IEntity
{
    /// <summary>Unique object id within the battle.</summary>
    int Id { get; }

    /// <summary>
    /// Display name: the airframe name for aircraft, the unit name for ground units and
    /// ships, the type name for missiles and bullets. (An aircraft's radio callsign is a
    /// separate property on <see cref="Aircraft"/>, not this.)
    /// </summary>
    string Name { get; }

    /// <summary>Which side this object belongs to.</summary>
    Faction Faction { get; }

    /// <summary>What kind of object this is.</summary>
    EntityKind Kind { get; }

    /// <summary>Position in the local world frame (meters; +Y = north, +Z = up).</summary>
    Vec3 Pos { get; }

    /// <summary>Velocity vector (m/s) in the local world frame.</summary>
    Vec3 Velocity { get; }

    /// <summary>Roll (rad, + = right wing down).</summary>
    double Roll { get; }

    /// <summary>Pitch (rad, + = nose up).</summary>
    double Pitch { get; }

    /// <summary>Yaw (rad, 0 = north, clockwise).</summary>
    double Yaw { get; }

    /// <summary>Heading - an alias for <see cref="Yaw"/>.</summary>
    double Heading => Yaw;

    /// <summary>Whether the object is still operational.</summary>
    bool Alive { get; }

    /// <summary>Health / structural integrity, 1 = pristine, 0 = destroyed.</summary>
    double Integrity { get; }

    /// <summary>Airspeed (total speed through the air), m/s.</summary>
    double Airspeed { get; }

    /// <summary>Current load factor in g.</summary>
    double LoadFactor { get; }

    /// <summary>Angle of attack (rad).</summary>
    double AngleOfAttack { get; }

    /// <summary>
    /// Remaining fuel / propellant. Kilograms for aircraft; a 0..1 fraction for
    /// missiles; kilograms for ships and vehicles.
    /// </summary>
    double Fuel { get; }

    /// <summary>State of the entity's own radar / guidance radar.</summary>
    RadarState RadarState { get; }

    /// <summary>
    /// Geographic coordinates (WGS84 degrees lat/lon + meters altitude) using the
    /// battle area's <see cref="GeoTransform"/>.
    /// </summary>
    (double Lat, double Lon, double Alt) ToGeo(GeoTransform geo) => geo.ToGeo(Pos);
}

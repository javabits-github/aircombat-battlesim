using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

public enum WeaponKind { Gun, IrMissile, ArhMissile }

public enum MissileState { Coast, Seek, Dead }

/// <summary>Static definition of a missile type.</summary>
public sealed class MissileType
{
    public required WeaponKind Kind { get; init; }
    public required string Name { get; init; }
    public required double Speed { get; init; }        // m/s
    public required double MaxRange { get; init; }     // m (energy-limited)
    public required double LaunchRange { get; init; }  // m
    public required double LockRange { get; init; }    // m
    public required double MaxAspect { get; init; }    // rad, tail-chase limit for lock
    public required double TurnRate { get; init; }     // rad/s guidance authority
    public required double Pk { get; init; }           // base hit probability
    public required double Proximity { get; init; }    // m, proximity fuse

    /// <summary>
    /// Seeker acquisition range (m): the seeker can only track the target while it is
    /// this close. Beyond it the missile coasts straight (no guidance) — this is what
    /// makes the honest launch aim actually matter, since the seeker can't re-converge
    /// on truth from far away.
    /// </summary>
    public required double SeekerRange { get; init; }

    /// <summary>
    /// Base seeker position error (m), scaled up by range in the weapons system. The
    /// seeker is a dedicated, high-quality sensor, so this is smaller than an air radar's.
    /// </summary>
    public required double SeekerError { get; init; }
}

/// <summary>
/// Built-in missile types. The prototype ships one (IR); adding a new weapon system is
/// just adding another data instance here — the weapons system is data-driven.
/// </summary>
public static class MissileTypes
{
    /// <summary>
    /// Short-range infrared homing missile: fast lock, tight turn, big aspect limit.
    /// <b>Speed is ~Mach 2 (700 m/s)</b> — deliberately faster than a fighter's afterburner
    /// speed (~590 m/s). An IR missile that is slower than its target can never close on one
    /// that turns directly away and lights the afterburner (the standard evade), so it would
    /// expire at a few km off the target with a 0% hit rate regardless of seeker quality (P3).
    /// The speed is kept moderate (not Mach 2.5) so the missile does not overshoot a turning
    /// target and fly out of the battle area; the range budget is sized so the missile has the
    /// energy to close from the launch range on a fleeing target.
    /// </summary>
    public static MissileType Ir { get; } = new()
    {
        Kind = WeaponKind.IrMissile,
        Name = "IR",
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,      // ~69°
        TurnRate = 22,
        Pk = 0.75,
        Proximity = 18,
        SeekerRange = 4_000,   // IR seekers have a short acquisition range
        SeekerError = 15,
    };

    /// <summary>
    /// Surface-to-air missile (radar-guided): fast, launched from a SAM site. Hard to
    /// evade with maneuvers — chaff is the countermeasure. Short/medium range so the
    /// site's envelope is a zone to avoid rather than the whole map.
    /// </summary>
    public static MissileType Sam { get; } = new()
    {
        Kind = WeaponKind.ArhMissile,
        Name = "SAM",
        Speed = 1_400,
        MaxRange = 30_000,
        LaunchRange = 25_000,
        LockRange = 20_000,
        MaxAspect = 1.5,      // ground can engage most aspects
        TurnRate = 8,
        Pk = 0.6,
        Proximity = 30,
        SeekerRange = 20_000,  // radar seekers track from much further out
        SeekerError = 20,
    };
}

/// <summary>A live missile in the world. Implements <see cref="IEntity"/>.</summary>
public sealed class Missile : IEntity
{
    public int Id { get; }
    public required MissileType Type { get; init; }
    public required int LauncherId { get; init; }

    /// <summary>The launching faction (set at launch).</summary>
    public Faction Faction { get; init; }

    /// <summary>True if launched from a ground unit (SAM); false if from an aircraft.</summary>
    public bool LauncherIsGround { get; init; }

    public int? TargetId { get; set; }
    public Vec3 Pos { get; set; }
    public Vec3 Vel { get; set; }
    public double Travelled { get; set; }
    public double Age { get; set; }
    public MissileState State { get; set; } = MissileState.Coast;
    public double CoastTime { get; set; } = 1.2;
    public bool Decoyed { get; set; }

    /// <summary>
    /// The missile's own seeker track on the target: a maneuvering-aware Kalman filter
    /// (constant-acceleration model with adaptive process noise) built from the seeker's
    /// noisy measurements. The missile steers on this estimate (not the target's true
    /// state), so sensor error propagates through the whole shot — the seeker cannot
    /// re-converge on truth the way a god-view guidance would. The CA model + adaptive gain
    /// is what lets the seeker keep up with a turning/evading target (P3).
    /// </summary>
    public KalmanTrack? SeekerTrack { get; set; }

    /// <summary>Current guidance load factor in g (set by the weapons system while steering).</summary>
    public double LoadFactor { get; set; } = 1.0;

    public Missile(int id) { Id = id; }

    public double Speed => Vel.Length;

    // --- IEntity: the unified dynamic-object view -------------------------------

    /// <summary>A generated name, e.g. "IR-0007" or "SAM-0012".</summary>
    public string Name => $"{Type.Name}-{Id:D4}";

    public EntityKind Kind => EntityKind.Missile;

    public Vec3 Velocity => Vel;

    public double Roll => 0.0;

    /// <summary>Pitch (rad, + nose up), derived from the velocity vector.</summary>
    public double Pitch
    {
        get
        {
            var hSpeed = Math.Sqrt(Vel.X * Vel.X + Vel.Y * Vel.Y);
            return Math.Atan2(Vel.Z, Math.Max(1.0, hSpeed));
        }
    }

    /// <summary>Yaw (rad, 0 = north, clockwise), derived from the velocity vector.</summary>
    public double Yaw => Vec3.HeadingOf(Vel);

    public bool Alive => State != MissileState.Dead;

    public double Integrity => Alive ? 1.0 : 0.0;

    public double Airspeed => Vel.Length;

    public double AngleOfAttack => 0.0;

    /// <summary>Remaining propellant as a 0..1 fraction of the missile's energy budget.</summary>
    public double Fuel => Math.Max(0.0, 1.0 - Travelled / Math.Max(1.0, Type.MaxRange));

    /// <summary>A radar-guided missile in its seek phase is tracking; otherwise no radar.</summary>
    public RadarState RadarState =>
        State == MissileState.Seek && Type.Kind == WeaponKind.ArhMissile
            ? RadarState.Track
            : RadarState.Off;
}

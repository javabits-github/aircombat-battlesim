namespace AirCombat.Core.Air;

/// <summary>
/// The subsystems a hit can specifically damage (I1 - subsystem damage). Each is a
/// functional system with its own health (<see cref="AircraftSubsystems"/>); the
/// airframe's aggregate <see cref="Aircraft.Integrity"/> stays the structural channel.
/// A damaging hit rolls a <b>location</b> (<see cref="Tuning.Subsystems"/>'s weights)
/// and the struck subsystem takes the damage: structure and function fail together,
/// each on its own scale - the airframe dies at Integrity &lt;= 0 (or inside a warhead's
/// lethal radius), a subsystem at its own &lt;= 0, where its mission effect fires.
/// </summary>
public enum AircraftSubsystem
{
    /// <summary>The engine - thrust (and the fuel burn that rides on it). Loss: the jet glides.</summary>
    Engine,

    /// <summary>
    /// The fire-control / detection radar - the launcher of every radar-guided weapon
    /// (SARH illumination, ARH cueing, the ground picture). Loss: the radar goes dark,
    /// radar-guided shots are refused, and a SARH missile already in flight loses its
    /// illumination (<c>MissileGuidance</c> reads <see cref="Aircraft.RadarOn"/>).
    /// </summary>
    Radar,

    /// <summary>
    /// The flight controls - control runs, hydraulics, the authority the pilot's
    /// commands fly through. Damage: reduced G authority. Loss: unrecoverable - the
    /// jet crashes (the sim has no spin dynamics; the loss is the loss).
    /// </summary>
    FlightControls,

    /// <summary>
    /// The pilot - the human in the loop. Damage: the G tolerance and situational
    /// awareness degrade (<c>PilotPhysiology</c>'s injury scaling). Loss: the pilot is
    /// killed - the jet crashes.
    /// </summary>
    Pilot,
}

/// <summary>
/// The runtime health of an aircraft's four subsystems (I1): each 0..1, 1.0 = intact.
/// Damage is applied by the weapons' damage path (<c>Lethality.ApplyDamage</c>) to the
/// subsystem a hit's location roll strikes; a subsystem that crosses 0 is <b>lost</b>
/// and its mission effect fires (once - <see cref="Damage"/> reports the crossing).
/// A destroyed airframe's subsystems are zeroed with it (<see cref="FlightModel.Destroy"/>).
/// Plain mutable state, like <see cref="Aircraft.Integrity"/> - no RNG, no events here;
/// the callers own the consequences.
/// </summary>
public sealed class AircraftSubsystems
{
    /// <summary>The engine's health (0..1). 0 = lost: no thrust, the jet glides.</summary>
    public double Engine { get; set; } = 1.0;

    /// <summary>The radar's health (0..1). 0 = lost: dark, no radar-guided shots.</summary>
    public double Radar { get; set; } = 1.0;

    /// <summary>The flight controls' health (0..1). 0 = lost: the jet crashes.</summary>
    public double FlightControls { get; set; } = 1.0;

    /// <summary>The pilot's health (0..1). 0 = lost: the pilot is killed, the jet crashes.</summary>
    public double Pilot { get; set; } = 1.0;

    /// <summary>The health of one subsystem (0..1).</summary>
    public double Get(AircraftSubsystem kind) => kind switch
    {
        AircraftSubsystem.Engine => Engine,
        AircraftSubsystem.Radar => Radar,
        AircraftSubsystem.FlightControls => FlightControls,
        AircraftSubsystem.Pilot => Pilot,
        // Unreachable (the enum has exactly these four); the exhaustiveness arm an
        // enum switch expression must carry (cf. Lethality.WarheadExponent).
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown subsystem."),
    };

    /// <summary>
    /// Apply <paramref name="amount"/> of damage to one subsystem (clamped at 0 -
    /// overkill does not go negative) and report whether <b>this call</b> lost it:
    /// true only on the crossing (it was above 0, now it is at or below), so the
    /// caller's mission effect / event fires once per subsystem per aircraft.
    /// </summary>
    public bool Damage(AircraftSubsystem kind, double amount)
    {
        var before = Get(kind);
        var after = Math.Max(0.0, before - amount);
        switch (kind)
        {
            case AircraftSubsystem.Engine: Engine = after; break;
            case AircraftSubsystem.Radar: Radar = after; break;
            case AircraftSubsystem.FlightControls: FlightControls = after; break;
            case AircraftSubsystem.Pilot: Pilot = after; break;
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown subsystem.");
        }
        return before > 0 && after <= 0;
    }

    /// <summary>Whether a subsystem is lost (at or below 0).</summary>
    public bool Lost(AircraftSubsystem kind) => Get(kind) <= 0;

    /// <summary>Zero every subsystem (a destroyed airframe has no working systems).</summary>
    public void Zero()
    {
        Engine = 0;
        Radar = 0;
        FlightControls = 0;
        Pilot = 0;
    }
}

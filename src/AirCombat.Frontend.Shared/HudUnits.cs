using AirCombat.Core;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The display-unit conversions — the US/NATO cockpit convention (feet + knots). The sim
/// core and the data catalog stay SI end to end (meters, m/s); the conversion happens at
/// the display boundary, the way a real PFD converts from the avionics bus. One derivation
/// every cockpit frontend rides (the two-consumer rule, <c>frontend-shared-core.md</c>):
/// the Windows HUD, the web viewer, and the iOS cockpit all draw through these constants
/// rather than carrying their own copy. The terminal renders ASCII without this library
/// (it references Core only) and keeps its own small copy of the same two definitions.
/// </summary>
public static class HudUnits
{
    /// <summary>Feet per meter — exact (1 ft = 0.3048 m by definition).</summary>
    public const double FeetPerMeter = 1.0 / 0.3048;

    /// <summary>Knots per m/s — exact (1 kt = 1852 m / 3600 s by definition).</summary>
    public const double KnotsPerMs = 3600.0 / 1852.0;

    /// <summary>Altitude above mean sea level in feet (raw — the readout helper rounds).</summary>
    public static double Feet(double altitudeM) => altitudeM * FeetPerMeter;

    /// <summary>True airspeed in knots (raw — the readout helper rounds).</summary>
    public static double Knots(double speedMs) => speedMs * KnotsPerMs;

    /// <summary>
    /// The instrument's altitude readout: feet rounded to the nearest 10 ft — the
    /// altimeter's step (the metric frame rounded to 10 m the same way).
    /// </summary>
    public static double AltitudeReadoutFt(double altitudeM) => Math.Round(Feet(altitudeM) / 10.0) * 10.0;

    /// <summary>The instrument's airspeed readout: whole knots.</summary>
    public static double SpeedReadoutKts(double speedMs) => Math.Round(Knots(speedMs));

    /// <summary>
    /// Mach — the same derivation the flight model uses (<see cref="FlightModel.SpeedOfSound"/>
    /// at the jet's altitude, the ISA), so a Mach readout would agree with the physics that
    /// produced the speed. The HUD v1 does not draw it (the real cockpits put Mach on the
    /// MFDs, which carry no text); the derivation lives here for when they do.
    /// </summary>
    public static double Mach(double speedMs, double altitudeM) => speedMs / FlightModel.SpeedOfSound(altitudeM);
}

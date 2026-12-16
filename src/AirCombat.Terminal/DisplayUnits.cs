namespace AirCombat.Terminal;

/// <summary>
/// The display-unit conversions for the terminal's readouts — feet + knots, the US/NATO
/// cockpit convention. The sim is SI end to end (meters, m/s); the terminal converts at
/// the display boundary, the way a cockpit's instruments do. The cockpit frontends ride
/// the shared <c>HudUnits</c> (AirCombat.Frontend.Shared); the terminal references Core
/// only, so it keeps its own copy of the same two exact definitions (1 ft = 0.3048 m,
/// 1 kt = 1852 m / 3600 s).
/// </summary>
internal static class DisplayUnits
{
    /// <summary>Feet per meter — exact (1 ft = 0.3048 m by definition).</summary>
    internal const double FeetPerMeter = 1.0 / 0.3048;

    /// <summary>Knots per m/s — exact (1 kt = 1852 m / 3600 s by definition).</summary>
    internal const double KnotsPerMs = 3600.0 / 1852.0;

    /// <summary>Altitude in feet (raw — the caller formats).</summary>
    internal static double Feet(double altitudeM) => altitudeM * FeetPerMeter;

    /// <summary>Speed in knots (raw — the caller formats).</summary>
    internal static double Knots(double speedMs) => speedMs * KnotsPerMs;
}

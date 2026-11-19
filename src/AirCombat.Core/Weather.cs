using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Atmospheric conditions for a battle. Data-driven and settable per scenario.
/// Weather affects air density (performance), wind drift, sensor ranges and missile
/// reliability — so the same engagement plays out differently in a storm vs clear air.
/// </summary>
public sealed class Weather
{
    /// <summary>Wind speed in m/s.</summary>
    public double WindSpeed { get; set; }

    /// <summary>Heading the wind blows TOWARD (rad, 0 = north, clockwise).</summary>
    public double WindHeading { get; set; }

    /// <summary>Visibility multiplier 0..1 (1 = clear).</summary>
    public double Visibility { get; set; } = 1.0;

    /// <summary>Cloud cover 0..1.</summary>
    public double CloudCover { get; set; }

    /// <summary>Precipitation intensity 0..1 (rain/snow).</summary>
    public double Precipitation { get; set; }

    /// <summary>Temperature in °C (affects air density and thus performance).</summary>
    public double Temperature { get; set; } = 15;

    /// <summary>Clear skies: no wind, full visibility, no cloud or precipitation.</summary>
    public static Weather Clear() => new();

    /// <summary>Overcast: heavy cloud, reduced visibility, light wind.</summary>
    public static Weather Overcast() => new Weather
    {
        CloudCover = 0.8,
        Visibility = 0.6,
        WindSpeed = 8,
        WindHeading = Math.PI / 2,
    };

    /// <summary>Storm: strong wind, poor visibility, full cloud, heavy precipitation.</summary>
    public static Weather Storm() => new Weather
    {
        WindSpeed = 28,
        WindHeading = Math.PI / 3,
        Visibility = 0.25,
        CloudCover = 1.0,
        Precipitation = 0.85,
        Temperature = 8,
    };

    /// <summary>Wind as a velocity vector (m/s) the air mass moves with.</summary>
    public Vec3 WindVector => Vec3.FromHeading(WindHeading) * WindSpeed;

    /// <summary>
    /// Temperature-scaled sea-level air density (kg/m³). Colder air is denser and
    /// gives better thrust/lift; hotter air the opposite.
    /// </summary>
    public double SeaLevelDensity
    {
        get
        {
            // X5: at −273.15 °C (absolute zero) the ideal-gas denominator is zero and the
            // ratio would be Infinity. Clamp it to a tiny positive kelvin so a degenerate
            // temperature yields a large but finite density instead of NaN/Infinity.
            var kelvin = Math.Max(1e-6, 273.15 + Temperature);
            return FlightModel.SeaLevelDensity * (273.15 / kelvin);
        }
    }

    /// <summary>Combined sensor degradation 0..1 from clouds, rain and low visibility.</summary>
    public double SensorFactor =>
        MathUtil.Clamp(Visibility * (1.0 - 0.5 * CloudCover) * (1.0 - 0.5 * Precipitation), 0.05, 1.0);

    /// <summary>Missile hit-probability factor 0..1 (rain and clouds degrade seekers).</summary>
    public double MissileFactor =>
        MathUtil.Clamp(1.0 - 0.4 * Precipitation - 0.2 * CloudCover, 0.2, 1.0);

    /// <summary>A one-line human-readable description of the conditions (for the HUD/log).</summary>
    public string Summary =>
        $"wind {WindSpeed:F0}m/s, vis {Visibility:P0}, cloud {CloudCover:P0}, precip {Precipitation:P0}, {Temperature:F0}°C";
}

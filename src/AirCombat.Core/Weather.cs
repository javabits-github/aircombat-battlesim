using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Atmospheric conditions for a battle. Data-driven and settable per scenario.
/// Weather affects air density (performance), wind drift, sensor ranges and missile
/// reliability — so the same engagement plays out differently in a storm vs clear air.
///
/// <para><b>Time variation.</b> Each parameter is a <i>base</i> value (set via the property
/// setters) that can optionally oscillate over the battle clock: the current value is
/// <c>base + amplitude·sin(2π·Time/period + phase)</c>. With a zero amplitude (the default)
/// the parameter is static — the historical behaviour, so existing battles are unchanged.
/// The oscillation is a pure function of the sim clock (no RNG, no wall clock), so it is
/// <b>deterministic</b>: the same seed + scenario always yields the same weather trajectory.
/// <see cref="Advance"/> is called by the simulation once per tick; every consumer that reads
/// <see cref="Weather"/> (sensors, the flight model, missiles, the HUD) then sees the current
/// conditions, so a slowly-varying wind or building cloud cover plays out over the battle.</para>
/// </summary>
public sealed class Weather
{
    private const double TwoPi = 2.0 * Math.PI;

    // --- Base values (set via the public property setters) ---
    private double _windSpeed;
    private double _windHeading;
    private double _visibility = 1.0;
    private double _cloudCover;
    private double _precipitation;
    private double _temperature = 15;

    // --- Variation amplitudes (0 = static). Periods and phases are fixed physical defaults. ---
    private double _windSpeedAmp;
    private double _windHeadingAmp;
    private double _visibilityAmp;
    private double _cloudCoverAmp;
    private double _precipitationAmp;
    private double _temperatureAmp;

    // Fixed oscillation periods (seconds) and phases (radians). The phases are deliberately
    // different so the parameters do not all peak and trough in lockstep — the weather feels
    // less synthetic. Both are constants, so the trajectory is a fixed function of Time.
    private const double WindSpeedPeriod = 60;
    private const double WindHeadingPeriod = 120;
    private const double VisibilityPeriod = 1200;
    private const double CloudCoverPeriod = 1200;
    private const double PrecipitationPeriod = 900;
    private const double TemperaturePeriod = 3600;
    private const double WindSpeedPhase = 0.0;
    private const double WindHeadingPhase = 1.3;
    private const double VisibilityPhase = 2.1;
    private const double CloudCoverPhase = 3.7;
    private const double PrecipitationPhase = 4.9;
    private const double TemperaturePhase = 0.7;

    /// <summary>The battle clock (seconds) the weather has advanced to.</summary>
    public double Time { get; private set; }

    /// <summary>Wind speed in m/s (current: base + gust oscillation, clamped to ≥ 0).</summary>
    public double WindSpeed
    {
        get => MathUtil.Clamp(Osc(_windSpeed, _windSpeedAmp, WindSpeedPeriod, WindSpeedPhase), 0, 60);
        set => _windSpeed = value;
    }

    /// <summary>Heading the wind blows TOWARD (rad, 0 = north, clockwise; current: base + wobble).</summary>
    public double WindHeading
    {
        get => _windHeading + OscDelta(_windHeadingAmp, WindHeadingPeriod, WindHeadingPhase);
        set => _windHeading = value;
    }

    /// <summary>Visibility multiplier 0..1 (1 = clear; current: base + oscillation).</summary>
    public double Visibility
    {
        get => MathUtil.Clamp(Osc(_visibility, _visibilityAmp, VisibilityPeriod, VisibilityPhase), 0, 1);
        set => _visibility = value;
    }

    /// <summary>Cloud cover 0..1 (current: base + oscillation).</summary>
    public double CloudCover
    {
        get => MathUtil.Clamp(Osc(_cloudCover, _cloudCoverAmp, CloudCoverPeriod, CloudCoverPhase), 0, 1);
        set => _cloudCover = value;
    }

    /// <summary>Precipitation intensity 0..1 (rain/snow; current: base + oscillation).</summary>
    public double Precipitation
    {
        get => MathUtil.Clamp(Osc(_precipitation, _precipitationAmp, PrecipitationPeriod, PrecipitationPhase), 0, 1);
        set => _precipitation = value;
    }

    /// <summary>Temperature in °C (affects air density and thus performance; current: base + oscillation).</summary>
    public double Temperature
    {
        get => MathUtil.Clamp(Osc(_temperature, _temperatureAmp, TemperaturePeriod, TemperaturePhase), -60, 60);
        set => _temperature = value;
    }

    // --- Variation amplitudes (0 = static). Exposed so a scenario or test can tune how much
    //     each parameter swings. The oscillation timescale (period) and phase are fixed. ---
    /// <summary>Gust amplitude for the wind speed (m/s); 0 = steady wind.</summary>
    public double WindSpeedAmplitude { get => _windSpeedAmp; set => _windSpeedAmp = value; }
    /// <summary>Wobble amplitude for the wind heading (rad); 0 = steady direction.</summary>
    public double WindHeadingAmplitude { get => _windHeadingAmp; set => _windHeadingAmp = value; }
    /// <summary>Oscillation amplitude for visibility (fraction); 0 = steady.</summary>
    public double VisibilityAmplitude { get => _visibilityAmp; set => _visibilityAmp = value; }
    /// <summary>Oscillation amplitude for cloud cover (fraction); 0 = steady.</summary>
    public double CloudCoverAmplitude { get => _cloudCoverAmp; set => _cloudCoverAmp = value; }
    /// <summary>Oscillation amplitude for precipitation (fraction); 0 = steady.</summary>
    public double PrecipitationAmplitude { get => _precipitationAmp; set => _precipitationAmp = value; }
    /// <summary>Oscillation amplitude for temperature (°C); 0 = steady.</summary>
    public double TemperatureAmplitude { get => _temperatureAmp; set => _temperatureAmp = value; }

    /// <summary>
    /// Advance the weather clock by <paramref name="dt"/> seconds. The simulation calls this
    /// once per tick; the current parameter values (and thus the derived factors) then reflect
    /// the new time. A no-op on the values when every amplitude is zero (static weather).
    /// </summary>
    public void Advance(double dt) => Time += dt;

    // mean + amplitude·sin(2π·Time/period + phase). A zero amplitude returns the mean exactly
    // (and skips the trig), so static weather is bit-for-bit the historical behaviour.
    private double Osc(double mean, double amp, double period, double phase)
        => mean + (amp == 0 ? 0 : amp * Math.Sin(TwoPi * Time / period + phase));

    // The oscillation term alone (for the wind heading, an angle that must not be clamped).
    private double OscDelta(double amp, double period, double phase)
        => amp == 0 ? 0 : amp * Math.Sin(TwoPi * Time / period + phase);

    // --- Presets (static — zero amplitudes, the historical behaviour) ---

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

    // --- Varying presets (time-varying — the parameters oscillate around the base above) ---

    /// <summary>Mostly clear, but gusty: light wind that gusts and veers, minor cloud/vis swings.</summary>
    public static Weather ClearVarying() => new Weather
    {
        WindSpeed = 3, WindSpeedAmplitude = 5,
        WindHeading = Math.PI / 4, WindHeadingAmplitude = 0.4,
        Visibility = 1.0, VisibilityAmplitude = 0.1,
        CloudCover = 0.1, CloudCoverAmplitude = 0.2,
        Precipitation = 0, PrecipitationAmplitude = 0.05,
        Temperature = 15, TemperatureAmplitude = 3,
    };

    /// <summary>Overcast with building and clearing cloud, moderate wind and intermittent rain.</summary>
    public static Weather OvercastVarying() => new Weather
    {
        WindSpeed = 8, WindSpeedAmplitude = 6,
        WindHeading = Math.PI / 2, WindHeadingAmplitude = 0.4,
        Visibility = 0.6, VisibilityAmplitude = 0.2,
        CloudCover = 0.8, CloudCoverAmplitude = 0.2,
        Precipitation = 0.2, PrecipitationAmplitude = 0.2,
        Temperature = 12, TemperatureAmplitude = 3,
    };

    /// <summary>A storm that surges and lulls: strong gusting wind, swinging visibility and rain.</summary>
    public static Weather StormVarying() => new Weather
    {
        WindSpeed = 28, WindSpeedAmplitude = 8,
        WindHeading = Math.PI / 3, WindHeadingAmplitude = 0.5,
        Visibility = 0.25, VisibilityAmplitude = 0.15,
        CloudCover = 1.0, CloudCoverAmplitude = 0.1,
        Precipitation = 0.85, PrecipitationAmplitude = 0.3,
        Temperature = 8, TemperatureAmplitude = 4,
    };

    // --- Derived quantities (read the *current* values, so they vary with the clock) ---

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

    /// <summary>
    /// Infrared attenuation 0..1 for the IRST: cloud droplets and rain absorb mid-wave
    /// infrared, so a fully overcast, heavily precipitating sky cuts the range to 0.1×
    /// (clear sky = 1).
    /// </summary>
    public double IrFactor =>
        MathUtil.Clamp(1.0 - 0.5 * CloudCover - 0.4 * Precipitation, 0.1, 1.0);

    /// <summary>A one-line human-readable description of the current conditions (for the HUD/log).</summary>
    public string Summary =>
        $"wind {WindSpeed:F0}m/s, vis {Visibility:P0}, cloud {CloudCover:P0}, precip {Precipitation:P0}, {Temperature:F0}°C";
}

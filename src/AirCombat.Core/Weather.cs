using System.Globalization;
using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// A single cloud volume (H2): a cylinder - a horizontal extent (a center and a radius) and
/// a vertical band (a <see cref="Base"/> and a <see cref="Top"/>, meters MSL). A discrete
/// occluder for the optical/IR sensors: a line of sight whose segment pierces the cell - or
/// ends inside it - is blocked for visual/IR; radar is all-weather and passes through. Cells
/// are static scenario data (they do not move; moving clouds are a documented follow-up).
/// </summary>
/// <param name="CenterX">The cell center's east coordinate (meters).</param>
/// <param name="CenterY">The cell center's north coordinate (meters).</param>
/// <param name="Radius">The cell's horizontal radius (meters, &gt; 0).</param>
/// <param name="Base">The cloud base - the bottom of the vertical band (meters MSL).</param>
/// <param name="Top">The cloud top - the top of the vertical band (meters MSL; &gt; <see cref="Base"/>).</param>
public sealed record CloudCell(double CenterX, double CenterY, double Radius, double Base, double Top);

/// <summary>
/// Atmospheric conditions for a battle. Data-driven and settable per scenario.
/// Weather affects air density (performance), wind drift, sensor ranges and missile
/// reliability - so the same engagement plays out differently in a storm vs clear air.
///
/// <para><b>Time variation.</b> Each parameter is a <i>base</i> value (set via the property
/// setters) that can optionally oscillate over the battle clock: the current value is
/// <c>base + amplitude*sin(2π*Time/period + phase)</c>. With a zero amplitude (the default)
/// the parameter is static - the historical behaviour, so existing battles are unchanged.
/// The oscillation is a pure function of the sim clock (no RNG, no wall clock), so it is
/// <b>deterministic</b>: the same seed + scenario always yields the same weather trajectory.
/// <see cref="Advance"/> is called by the simulation once per tick; every consumer that reads
/// <see cref="Weather"/> (sensors, the flight model, missiles, the HUD) then sees the current
/// conditions, so a slowly-varying wind or building cloud cover plays out over the battle.</para>
///
/// <para><b>Spatial variation (T3.3).</b> The weather is a <i>field</i>: conditions can also
/// vary by <see cref="At">location and altitude</see>. Two mechanisms, both pure functions of
/// (position, time) - no RNG, so the determinism contract holds: a <b>wind shear</b> (the
/// wind veers and strengthens with altitude, building over the <see cref="ShearHeight"/>
/// scale) and a <b>moving front</b> (a line of bad weather - extra cloud, rain, a wind shift
/// - that sweeps across the map at <see cref="FrontSpeed"/>). With every spatial parameter at
/// zero (the default) the field is constant: <see cref="At"/> returns the weather itself, so
/// existing battles are bit-for-bit unchanged. Consumers that need local conditions (the
/// flight model, sensors, missiles) sample the field at the entity's position via
/// <c>sim.WeatherAt(pos)</c> instead of reading the single global values; the global
/// properties (the HUD summary, the TacView line) keep reporting the reference conditions.</para>
///
/// <para><b>Cloud volumes, turbulence, icing (H2).</b> Clouds are no longer only a scalar:
/// <see cref="CloudCells"/> are discrete cloud volumes (cylinders - center, radius, base,
/// top) that <b>occlude</b> the optical/IR sensors (<see cref="OpticallyBlocked"/> - a visual/IR
/// ray through a cell yields no contact; radar is all-weather and passes through). The wind
/// also drives <b>turbulence</b>: <see cref="TurbulenceIntensity"/> scales with the local wind
/// speed, and the <see cref="At">sampled snapshot</see> carries the deterministic gust vector
/// (<see cref="TurbulenceGust"/>) the flight model adds to the air-mass drift - a pure function
/// of (position, time), no RNG, in the same house style as the shear and the front. Cold, moist
/// air <b>icings</b> the airframe: <see cref="IcingFactor"/> scales the thrust down (a minimal
/// continuous model; an accumulating ice state is a documented follow-up). Every mechanism is
/// inert under clear weather (no cells, zero wind, warm and dry), so the canonical battles -
/// all <see cref="Clear"/> - are bit-for-bit the pre-H2 simulation.</para>
/// </summary>
public sealed class Weather
{
    private const double TwoPi = 2.0 * Math.PI;

    // T3.4(f): the summary is product output (the HUD, the TacView log) - format it in the
    // invariant culture so a comma-decimal machine renders the same string.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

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
    // different so the parameters do not all peak and trough in lockstep - the weather feels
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

    /// <summary>Wind speed in m/s (current: base + gust oscillation, clamped to >= 0).</summary>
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

    // --- Spatial variation (T3.3): how the conditions vary across the map and with
    //     altitude. Every parameter defaults to "no effect" (zero), so a weather without
    //     spatial parameters is sampled identically at every point - the historical
    //     single-condition behaviour, bit-for-bit. ---

    /// <summary>Wind shear magnitude (m/s) at full altitude: the extra wind the profile adds; 0 = no shear.</summary>
    public double ShearSpeed { get; set; }

    /// <summary>Heading (rad, 0 = north) the shear wind blows toward.</summary>
    public double ShearHeading { get; set; }

    /// <summary>Altitude scale (m) over which the shear builds up from the surface (0 = no shear).</summary>
    public double ShearHeight { get; set; } = 4_000;

    /// <summary>Speed (m/s) at which the front moves; 0 = a static band (the effect still varies by location).</summary>
    public double FrontSpeed { get; set; }

    /// <summary>Heading (rad, 0 = north) the front travels toward.</summary>
    public double FrontHeading { get; set; }

    /// <summary>Width (m) of the front's transition zone: the blend is 1 a half-width behind the line, 0 a half-width ahead.</summary>
    public double FrontWidth { get; set; } = 15_000;

    /// <summary>The front line's anchor at t = 0, as a fraction of the map width (0 = west edge, 1 = east edge, 0.5 = center).</summary>
    public double FrontOriginX { get; set; } = 0.5;

    /// <summary>The front line's anchor at t = 0, as a fraction of the map depth (0 = south edge, 1 = north edge, 0.5 = center).</summary>
    public double FrontOriginY { get; set; } = 0.5;

    /// <summary>Cloud-cover delta the front adds (fraction, may be negative); 0 = no effect.</summary>
    public double FrontCloudDelta { get; set; }

    /// <summary>Precipitation delta the front adds (fraction, may be negative); 0 = no effect.</summary>
    public double FrontPrecipitationDelta { get; set; }

    /// <summary>Visibility delta the front adds (fraction, usually negative); 0 = no effect.</summary>
    public double FrontVisibilityDelta { get; set; }

    /// <summary>Temperature delta the front adds (°C, usually negative - a cold front); 0 = no effect.</summary>
    public double FrontTemperatureDelta { get; set; }

    /// <summary>Wind delta (m/s) the front adds - the thermal wind across the front; 0 = no effect.</summary>
    public double FrontWindDelta { get; set; }

    /// <summary>Heading (rad, 0 = north) the front's wind blows toward.</summary>
    public double FrontWindHeading { get; set; }

    /// <summary>Whether the weather varies across space (a wind shear and/or a front).</summary>
    public bool HasSpatialVariation =>
        ShearSpeed != 0 || HasFront;

    /// <summary>Whether a front is present (any non-zero front effect).</summary>
    public bool HasFront =>
        FrontCloudDelta != 0 || FrontPrecipitationDelta != 0 || FrontVisibilityDelta != 0 ||
        FrontTemperatureDelta != 0 || FrontWindDelta != 0;

    // --- Cloud volumes, turbulence, icing (H2) ------------------------------------------

    /// <summary>
    /// The cloud cells (H2): discrete cloud volumes that occlude the optical/IR sensors.
    /// Empty (the default - every existing scenario) means nothing is occluded, so the battle
    /// is bit-for-bit the pre-H2 simulation. Cells are static scenario data and are read from
    /// the reference weather, not folded into the <see cref="At">snapshot</see>: occlusion is
    /// a property of a ray between two points, not of one point. They are orthogonal to the
    /// scalar <see cref="CloudCover"/> (the statistical range scaling) - a cell is a solid
    /// volume you cannot see through, whatever the cover says.
    /// </summary>
    public List<CloudCell> CloudCells { get; } = new();

    /// <summary>
    /// Whether the segment from->to is blocked by a cloud cell (H2): the optical/IR sensors
    /// (visual, IR lock, IRST) cannot see through cloud - a line of sight whose segment
    /// pierces a cell, or ends inside one, yields no contact. Radar is all-weather and passes
    /// through (its range already rides <see cref="SensorFactor"/>). The cell is a solid
    /// cylinder - a grazing ray counts as blocked (binary occlusion; a density-weighted
    /// attenuation is a documented follow-up). Pure geometry - no RNG, deterministic.
    /// </summary>
    public bool OpticallyBlocked(Vec3 from, Vec3 to)
    {
        if (CloudCells.Count == 0) return false;
        foreach (var cell in CloudCells)
            if (SegmentPiercesCell(from, to, cell))
                return true;
        return false;
    }

    /// <summary>
    /// Exact segment-vs-cylinder test: the segment's XY projection against the cell circle (a
    /// quadratic in the segment parameter <c>t</c> ∈ [0, 1]), intersected with the cell's Z
    /// band (z is linear in the same <c>t</c>). The two <c>t</c> intervals must overlap for
    /// the ray to be blocked. A segment with no XY motion is vertical: it pierces only when
    /// directly under the column.
    /// </summary>
    private static bool SegmentPiercesCell(Vec3 from, Vec3 to, CloudCell cell)
    {
        // The XY projection: |f + t*d|^2 = r^2.
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var fx = from.X - cell.CenterX;
        var fy = from.Y - cell.CenterY;
        var a = dx * dx + dy * dy;
        double t0, t1;
        if (a <= 1e-12)
        {
            // Vertical segment: inside the column only if directly under it.
            if (fx * fx + fy * fy > cell.Radius * cell.Radius) return false;
            t0 = 0; t1 = 1;
        }
        else
        {
            var b = 2 * (fx * dx + fy * dy);
            var c = fx * fx + fy * fy - cell.Radius * cell.Radius;
            var disc = b * b - 4 * a * c;
            if (disc < 0) return false;
            var sq = Math.Sqrt(disc);
            t0 = Math.Max((-b - sq) / (2 * a), 0);
            t1 = Math.Min((-b + sq) / (2 * a), 1);
            if (t0 > t1) return false; // the circle is crossed beyond the segment
        }

        // The Z band: solve z(t) ∈ [Base, Top].
        var dz = to.Z - from.Z;
        double z0, z1;
        if (Math.Abs(dz) < 1e-12)
        {
            // Horizontal segment: in the band or not at all.
            if (from.Z < cell.Base || from.Z > cell.Top) return false;
            z0 = 0; z1 = 1;
        }
        else
        {
            var tb = (cell.Base - from.Z) / dz;
            var tt = (cell.Top - from.Z) / dz;
            z0 = Math.Max(Math.Min(tb, tt), 0);
            z1 = Math.Min(Math.Max(tb, tt), 1);
            if (z0 > z1) return false; // the band is crossed beyond the segment
        }

        return Math.Max(t0, z0) <= Math.Min(t1, z1);
    }

    // Turbulence constants (H2) - physical defaults, the same house style as the oscillation
    // periods above (fixed, documented, not scenario-tunable): a 40 m/s wind is fully
    // turbulent; the gust amplitude is a fraction of the local wind speed scaled by the
    // intensity; the pseudo-noise runs at a ~42 s temporal and ~5 km spatial base scale.
    private const double TurbulenceFullSpeed = 40.0;
    private const double TurbulenceGustFactor = 0.15;
    private const double TurbulenceTimeFreq = 0.15;
    private const double TurbulenceSpaceFreq = 0.0013;

    /// <summary>
    /// The turbulent gust velocity (m/s) at a sampled point (H2) - the fluctuating air-mass
    /// motion the flight model adds to the wind drift. Zero on the reference (global) weather:
    /// a gust is a field property and needs a position, so only the snapshot <see cref="At">
    /// At</see> returns carries one. A pure function of (position, time) - no RNG, so the
    /// determinism contract holds.
    /// </summary>
    public Vec3 TurbulenceGust { get; init; }

    /// <summary>
    /// Turbulence intensity 0..1 from the current wind (H2): mechanical turbulence scales
    /// with the wind - <c>TurbulenceFullSpeed</c> (40 m/s) and above is fully turbulent. A
    /// pure function (no RNG); calm air is exactly 0, so Clear weather carries no gust and is
    /// bit-for-bit the pre-H2 flight model.
    /// </summary>
    public double TurbulenceIntensity => MathUtil.Clamp(WindSpeed / TurbulenceFullSpeed, 0, 1);

    /// <summary>
    /// The gust pseudo-noise (H2): each axis a sum of two sines with golden-ratio-scaled
    /// frequencies - the C7 scan-ripple trick (irrational frequency ratios, so no two components
    /// lock into a short repeat) - and position/phase offsets, so the gust varies smoothly over
    /// kilometres and tens of seconds. Deterministic, continuous, RNG-free.
    /// </summary>
    private static Vec3 GustVector(Vec3 pos, double time, double amplitude)
    {
        const double Phi = 1.618033988749895;
        var t = TurbulenceTimeFreq * time;
        var x = TurbulenceSpaceFreq * pos.X;
        var y = TurbulenceSpaceFreq * pos.Y;
        var z = TurbulenceSpaceFreq * pos.Z;
        var gx = Math.Sin(t + x + 0.7) + Math.Sin(Phi * t + Phi * y + 2.1);
        var gy = Math.Sin(Phi * t + y + 4.2) + Math.Sin(t / Phi + Phi * x + 1.4);
        var gz = Math.Sin(Phi * t + z + 5.6) + Math.Sin(t / Phi + Phi * z + 3.3);
        return new Vec3(gx, gy, gz) * amplitude;
    }

    // Icing constants (H2) - physical defaults: icing forms below +5 °C in moist air, worst
    // near -15 °C, and costs at most a quarter of the thrust (a minimal continuous model -
    // an accumulating ice state is a documented follow-up).
    private const double IcingOnsetTempC = 5.0;
    private const double IcingSevereTempC = -15.0;
    private const double IcingMaxThrustLoss = 0.25;

    /// <summary>
    /// Icing factor 0..1 (H2): 1 = no icing. Airframe icing forms in cold, moist air - below
    /// the onset temperature with cloud or precipitation - and costs thrust (the flight model
    /// scales it). A pure function of the local conditions, so a cold front feels it (its
    /// temperature delta rides the snapshot); Clear air (warm and dry) is exactly 1 - the
    /// thrust is bit-for-bit the pre-H2 one.
    /// </summary>
    public double IcingFactor
    {
        get
        {
            if (Temperature >= IcingOnsetTempC) return 1.0;
            var moisture = MathUtil.Clamp(CloudCover + Precipitation, 0, 1);
            if (moisture <= 0) return 1.0;
            var cold = (IcingOnsetTempC - Temperature) / (IcingOnsetTempC - IcingSevereTempC);
            return 1.0 - IcingMaxThrustLoss * MathUtil.Clamp(cold, 0, 1) * moisture;
        }
    }

    /// <summary>
    /// Advance the weather clock by <paramref name="dt"/> seconds. The simulation calls this
    /// once per tick; the current parameter values (and thus the derived factors) then reflect
    /// the new time. A no-op on the values when every amplitude is zero (static weather).
    /// </summary>
    public void Advance(double dt) => Time += dt;

    // --- Spatial sampling (T3.3) ------------------------------------------------------

    /// <summary>
    /// Sample the weather field at <paramref name="pos"/>: the conditions an entity at that
    /// point experiences. The result is a <see cref="Weather"/> snapshot - the current
    /// (time-varying) values plus the spatial terms (the wind shear at the position's
    /// altitude and the front's effect at its location) folded into the base values, with
    /// zero amplitudes (a frozen instant). All derived quantities (<see cref="WindVector"/>,
    /// <see cref="SeaLevelDensity"/>, <see cref="SensorFactor"/>, ...) then follow from the
    /// local conditions, so a consumer that reads the snapshot sees exactly what the entity
    /// feels.
    ///
    /// <para><b>Backward compatible:</b> when the weather has no spatial variation (every
    /// spatial parameter at zero) the field is constant, and this returns <c>this</c> -
    /// the same object, the same values, no allocation - so existing battles are
    /// bit-for-bit unchanged.</para>
    ///
    /// <para><paramref name="mapWidth"/>/<paramref name="mapDepth"/> (meters) resolve the
    /// front's map-relative anchor (<see cref="FrontOriginX"/>/<see cref="FrontOriginY"/>
    /// are fractions of the map). They are only needed when a front is present; the
    /// simulation supplies them via <c>sim.WeatherAt(pos)</c>. A front without map
    /// dimensions is a caller error and throws.</para>
    /// </summary>
    public Weather At(Vec3 pos, double? mapWidth = null, double? mapDepth = null)
    {
        // H2: turbulence is a field property too - calm air (zero wind) has none, so the
        // same-object fast path survives for Clear weather (the bit-for-bit invariant).
        if (!HasSpatialVariation && TurbulenceIntensity == 0)
            return this; // a spatially constant, calm field: the same conditions everywhere

        var blend = FrontBlend(pos, mapWidth, mapDepth);

        // The local wind vector: the current (time-varying) base wind, plus the altitude
        // shear, plus the front's thermal wind (scaled by the blend).
        var wind = WindVector;
        if (ShearSpeed != 0)
            wind = wind + Vec3.FromHeading(ShearHeading) * ShearSpeed * ShearProfile(pos.Z, ShearHeight);
        if (FrontWindDelta != 0)
            wind = wind + Vec3.FromHeading(FrontWindHeading) * FrontWindDelta * blend;

        var speed = wind.Length;
        // H2: the turbulent gust at this point - the fluctuating air-mass motion the flight
        // model adds to the drift. It scales with the local wind (gusty weather is turbulent
        // weather); zero in calm air. A pure function of (position, time) - no RNG.
        var intensity = MathUtil.Clamp(speed / TurbulenceFullSpeed, 0, 1);
        var gust = intensity == 0
            ? Vec3.Zero
            : GustVector(pos, Time, TurbulenceGustFactor * speed * intensity);

        var snapshot = new Weather
        {
            // The snapshot stores the (clamped) values it will report: a zero-amplitude
            // weather's getters return the stored values exactly, so the snapshot is a
            // frozen instant of the field at (pos, Time). (The wind is decomposed from the
            // vector - a ~1e-16 round-trip, deterministic; a dead-calm wind keeps the base
            // heading, since a zero vector has none.)
            WindSpeed = MathUtil.Clamp(speed, 0, 60),
            WindHeading = speed > 1e-9 ? Vec3.HeadingOf(wind) : WindHeading,
            Visibility = MathUtil.Clamp(Visibility + FrontVisibilityDelta * blend, 0, 1),
            CloudCover = MathUtil.Clamp(CloudCover + FrontCloudDelta * blend, 0, 1),
            Precipitation = MathUtil.Clamp(Precipitation + FrontPrecipitationDelta * blend, 0, 1),
            Temperature = MathUtil.Clamp(Temperature + FrontTemperatureDelta * blend, -60, 60),
            TurbulenceGust = gust,
        };
        return snapshot;
    }

    /// <summary>
    /// The front's blend factor at <paramref name="pos"/>: 1 fully behind the front (inside
    /// its weather), 0 fully ahead, and a linear ramp across the transition zone
    /// (<see cref="FrontWidth"/>). The front line is its t = 0 anchor (a map fraction,
    /// resolved against <paramref name="mapWidth"/>/<paramref name="mapDepth"/>) advanced
    /// along its travel direction by <c>FrontSpeed * Time</c>; the signed distance along
    /// that direction is negative behind the line. A pure function of (position, time) -
    /// deterministic. Returns 0 when no front is present.
    /// </summary>
    public double FrontBlend(Vec3 pos, double? mapWidth = null, double? mapDepth = null)
    {
        if (!HasFront) return 0;
        if (mapWidth is not { } width || mapDepth is not { } depth || width <= 0 || depth <= 0)
            throw new ArgumentException(
                "The front's map-relative origin cannot be resolved: pass the map width and depth.",
                nameof(mapWidth));

        var dir = Vec3.FromHeading(FrontHeading);
        var ax = FrontOriginX * width + dir.X * FrontSpeed * Time;
        var ay = FrontOriginY * depth + dir.Y * FrontSpeed * Time;
        // Signed distance along the travel direction: negative = behind the front (inside).
        var d = (pos.X - ax) * dir.X + (pos.Y - ay) * dir.Y;
        // A zero-width front is a sharp step; otherwise a linear ramp over FrontWidth.
        return FrontWidth <= 0 ? (d < 0 ? 1.0 : 0.0) : MathUtil.Clamp(0.5 - d / FrontWidth, 0, 1);
    }

    /// <summary>
    /// The shear profile at an altitude: <c>1 - e^(-z/H)</c> - 0 at the surface, rising
    /// smoothly toward 1 with altitude (63% at one scale height, 86% at two). The wind
    /// shear is added in proportion to this, so the surface keeps the base wind and the
    /// full shear is felt only at altitude. A non-positive scale height means "fully built
    /// at all altitudes" (a degenerate but harmless configuration).
    /// </summary>
    private static double ShearProfile(double z, double height) =>
        height <= 0 ? 1.0 : 1.0 - Math.Exp(-Math.Max(0, z) / height);

    // mean + amplitude*sin(2π*Time/period + phase). A zero amplitude returns the mean exactly
    // (and skips the trig), so static weather is bit-for-bit the historical behaviour.
    private double Osc(double mean, double amp, double period, double phase)
        => mean + (amp == 0 ? 0 : amp * Math.Sin(TwoPi * Time / period + phase));

    // The oscillation term alone (for the wind heading, an angle that must not be clamped).
    private double OscDelta(double amp, double period, double phase)
        => amp == 0 ? 0 : amp * Math.Sin(TwoPi * Time / period + phase);

    // --- Presets (static - zero amplitudes, the historical behaviour) ---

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

    // --- Varying presets (time-varying - the parameters oscillate around the base above) ---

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

    // --- Spatial presets (T3.3 - conditions that vary by location and/or altitude) ---

    /// <summary>
    /// A cold front sweeping across the map: mostly clear air with a band of heavy cloud,
    /// rain, cooler air and a wind shift moving across the theater (10 m/s ~ 36 km/h, a
    /// brisk frontal passage), plus low-level wind shear. The front starts at the west edge
    /// and moves east; <paramref name="mapWidth"/> (meters) scales the band's width to the
    /// theater (10% of the map, minimum 10 km), so the same preset reads plausibly on a
    /// 40 km skirmish box or a 400 km modern map. Without a width, a fixed 20 km band.
    /// </summary>
    public static Weather FrontalPassage(double? mapWidth = null)
    {
        var width = mapWidth is { } w ? Math.Max(10_000, 0.10 * w) : 20_000;
        return new Weather
        {
            WindSpeed = 4, WindHeading = Math.PI / 2,
            Visibility = 1.0,
            CloudCover = 0.1,
            Temperature = 15,
            FrontSpeed = 10, FrontHeading = Math.PI / 2, // eastward, from the west edge
            FrontWidth = width,
            FrontOriginX = 0.0, FrontOriginY = 0.5,
            FrontCloudDelta = 0.7,         // 0.1 -> 0.8 inside the front
            FrontPrecipitationDelta = 0.5, // 0 -> 0.5
            FrontVisibilityDelta = -0.4,   // 1.0 -> 0.6
            FrontTemperatureDelta = -8,    // 15 -> 7 °C
            FrontWindDelta = 12, FrontWindHeading = Math.PI / 4, // a veer inside the front
            ShearSpeed = 8, ShearHeading = Math.PI / 3, ShearHeight = 4_000,
        };
    }

    /// <summary>
    /// Wind shear: calm, mostly clear air whose wind veers and strengthens with altitude
    /// (a 15 m/s shear building over 3 km - a low-level jet). No front, no cloud: this
    /// isolates the altitude-shear mechanism (the flight model feels it through wind drift
    /// and air density; pilots at different altitudes fly in different winds).
    /// </summary>
    public static Weather Shear() => new Weather
    {
        WindSpeed = 5, WindHeading = Math.PI / 2,
        Visibility = 1.0,
        CloudCover = 0.1,
        ShearSpeed = 15, ShearHeading = Math.PI / 3, ShearHeight = 3_000,
    };

    // --- Derived quantities (read the *current* values, so they vary with the clock) ---

    /// <summary>Wind as a velocity vector (m/s) the air mass moves with.</summary>
    public Vec3 WindVector => Vec3.FromHeading(WindHeading) * WindSpeed;

    /// <summary>
    /// Temperature-scaled sea-level air density (kg/m^3). Colder air is denser and
    /// gives better thrust/lift; hotter air the opposite.
    /// </summary>
    public double SeaLevelDensity
    {
        get
        {
            // X5: at -273.15 °C (absolute zero) the ideal-gas denominator is zero and the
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
    /// infrared, so a fully overcast, heavily precipitating sky cuts the range to 0.1x
    /// (clear sky = 1).
    /// </summary>
    public double IrFactor =>
        MathUtil.Clamp(1.0 - 0.5 * CloudCover - 0.4 * Precipitation, 0.1, 1.0);

    /// <summary>
    /// A one-line human-readable description of the current conditions (for the HUD/log).
    /// When the weather carries spatial variation, a short marker notes it (the local
    /// effects themselves are per-position and not part of the reference summary).
    /// </summary>
    public string Summary =>
        $"wind {WindSpeed.ToString("F0", Inv)}m/s, vis {Visibility.ToString("P0", Inv)}, cloud {CloudCover.ToString("P0", Inv)}, precip {Precipitation.ToString("P0", Inv)}, {Temperature.ToString("F0", Inv)}°C"
        + (HasFront ? " + front" : "")
        + (ShearSpeed != 0 ? " + shear" : "")
        + (CloudCells.Count > 0 ? " + " + CloudCells.Count.ToString(Inv) + " cloud cells" : "");
}

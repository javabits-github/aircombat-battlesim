namespace AirCombat.Frontend.Shared;

/// <summary>
/// Shapes one analog axis over time (W2): center trim -> gain -> clamp to the slot's range ->
/// dead zone (with rescale so full deflection still saturates) -> exponential smoothing. This is
/// the pure "calibration" half of the input mapping - the part the docs list as shared v1
/// content ("dead zones, smoothing, calibration") - kept as a small stateful class so the
/// <see cref="InputMapper"/> can own one per axis and unit tests can drive it with fixed steps.
///
/// <para><b>Dead zone:</b> a bipolar stick trims around its center (drift lives there); a
/// unipolar trigger trims from the released end. Inside the zone the value reads as rest; outside
/// it the remainder is rescaled to the full range, so a stick pushed to the stop still commands
/// full authority regardless of the dead zone.</para>
/// <para><b>Smoothing:</b> an exponential low-pass <c>y += (x - y) * (1 - e^(-dt/tau))</c>. The
/// first sample seeds the filter (no startup jump); <c>tau &lt;= 0</c> passes the value through
/// instantly. Smoothing is frame-rate independent through <c>dt</c>, so the same physical input
/// feels the same at 30 or 144 fps.</para>
/// </summary>
public sealed class AxisFilter
{
    private readonly double _lo;
    private readonly double _hi;
    private readonly double _span;
    private readonly double _halfSpan;
    private double _smoothed;
    private bool _seeded;

    /// <summary>The center trim (stick drift), applied before gain.</summary>
    public double Center { get; }

    /// <summary>The sensitivity multiplier.</summary>
    public double Gain { get; }

    /// <summary>The dead zone as a fraction of the range [0, 1).</summary>
    public double DeadZone { get; }

    /// <summary>The smoothing time constant in seconds (0 = instant).</summary>
    public double SmoothTau { get; }

    /// <summary>Whether the source is unipolar (0..1 - a trigger) rather than bipolar (-1..1 - a stick).</summary>
    public bool Unipolar { get; }

    /// <summary>Creates a filter for one axis. <paramref name="deadZone"/> is clamped to [0, 1). </summary>
    public AxisFilter(double center, double gain, double deadZone, double smoothTau, bool unipolar)
    {
        Center = center;
        Gain = gain <= 0 ? 1.0 : gain; // a non-positive gain is meaningless; fall back to unity
        DeadZone = Math.Clamp(deadZone, 0.0, 0.999);
        SmoothTau = smoothTau < 0 ? 0.0 : smoothTau;
        Unipolar = unipolar;
        _lo = unipolar ? 0.0 : -1.0;
        _hi = 1.0;
        _span = _hi - _lo;
        _halfSpan = _span / 2.0;
    }

    /// <summary>
    /// Shapes one raw sample and advances the smoothing state by <paramref name="dtSeconds"/>.
    /// A non-positive or NaN <paramref name="dtSeconds"/> holds the smoothed value (no advance)
    /// but still returns the shaped target - a paused frame must not teleport the axis.
    /// </summary>
    public double Next(double raw, double dtSeconds)
    {
        // 1. Center + gain, then clamp to the slot's natural range.
        var v = (raw - Center) * Gain;
        v = Math.Clamp(v, _lo, _hi);

        // 2. Dead zone (rescale the remainder to the full range).
        v = ApplyDeadZone(v);

        // 3. Smoothing (exponential low-pass, dt-aware).
        if (SmoothTau <= 0.0)
        {
            _smoothed = v;
            _seeded = true;
            return v;
        }

        if (double.IsNaN(dtSeconds) || dtSeconds <= 0.0)
        {
            // No time advance: hold the current smoothed value (but seed on the first sample).
            if (!_seeded)
            {
                _smoothed = v;
                _seeded = true;
            }

            return _smoothed;
        }

        var alpha = 1.0 - Math.Exp(-dtSeconds / SmoothTau);
        _smoothed = _seeded ? _smoothed + (v - _smoothed) * alpha : v;
        _seeded = true;
        return _smoothed;
    }

    /// <summary>Resets the smoothing state (a new battle starts from the raw value, not a stale glide).</summary>
    public void Reset()
    {
        _smoothed = 0.0;
        _seeded = false;
    }

    private double ApplyDeadZone(double v)
    {
        if (DeadZone <= 0.0)
        {
            return v;
        }

        if (Unipolar)
        {
            // Trigger: the dead zone is the released end. Map [lo + dz*span, hi] -> [lo, hi].
            var threshold = _lo + DeadZone * _span;
            if (v <= threshold)
            {
                return _lo;
            }

            return _lo + (v - threshold) / (_span * (1.0 - DeadZone)) * _span;
        }

        // Stick: the dead zone is around the center. Rescale the remainder to the full half-span.
        var mid = _lo + _halfSpan;
        var d = v - mid;
        var magnitude = Math.Abs(d);
        var zone = DeadZone * _halfSpan;
        if (magnitude <= zone)
        {
            return mid;
        }

        var scaled = (magnitude - zone) / (_halfSpan - zone) * _halfSpan;
        return mid + Math.Sign(d) * scaled;
    }
}
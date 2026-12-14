namespace AirCombat.Core.EW;

/// <summary>
/// The physics of a co-located airborne jammer against a monostatic radar (T3.2(a)).
/// Replaces the pre-T3.2 flat model (a fixed x0.5 range / quality factor anywhere
/// inside the jammer's envelope) with a range-dependent one.
///
/// The jammer sits on the target, so its noise signal and the target's radar return
/// arrive at the radar together. The jammer's signal decays as 1/R^2, the return decays
/// as 1/R^4, and the radar's own noise floor is range-independent. Detection requires
/// the return to beat the *combined* floor (noise + jamming), which yields a single
/// burn-through radius: the radar sees the jamming target only inside it - it "burns
/// through" the jamming as the target closes. The quality of a track degrades with
/// the jamming load, so a picture of a jamming target is worst where the jammer's
/// signal is strongest - close in.
///
/// The model is a pure function of the jammer's power, the radar's sensitivity, and
/// the geometry - no RNG, so it is deterministic by construction (the same inputs
/// give the same picture on every run). The target's RCS enters through the radar's
/// unjammed range (a stealth target's short range puts the radar closer to the
/// jammer's load, so the same jammer is more decisive against it), not through the
/// load itself (the jammer's signal is independent of the target).
/// </summary>
public static class JammingPhysics
{
    /// <summary>
    /// Reference jammer power (watts): the jammer that imposes a unit load on a
    /// standard radar (sensitivity 1) at the reference range. Airframe data files
    /// declare their jammer power in watts; the physics normalizes against this, so
    /// a "strong" jammer is simply a multiple of it.
    /// </summary>
    public const double ReferencePower = 1_000.0;

    /// <summary>
    /// Reference range (m): the scale at which the jammer's load is normalized. A
    /// reference jammer on a standard radar imposes a unit load at this range (a
    /// typical fighter's jammer envelope edge).
    /// </summary>
    public const double ReferenceRange = 30_000.0;

    /// <summary>
    /// The standard airborne noise jammer (watts): the jammer most modern fighters
    /// field. Three times the reference power, calibrated so that a standard jammer
    /// degrades a standard radar's track quality to about half at the edge of its
    /// envelope - the same magnitude as the pre-T3.2 flat factor, so battles do not
    /// shift when the flat model is retired.
    /// </summary>
    public const double StandardPower = 3_000.0;

    /// <summary>
    /// An air radar's sensitivity to jamming (its noise floor and processing gain,
    /// lumped): the baseline.
    /// </summary>
    public const double AirSensitivity = 1.0;

    /// <summary>
    /// A ground radar's sensitivity to jamming: a large ground dish gathers more of
    /// the jammer's noise than an airborne radar, so the same jammer loads it twice
    /// as hard. (Calibrated to the pre-T3.2 flat factors: ground tracks degraded to
    /// x0.35 where air tracks degraded to x0.5.)
    /// </summary>
    public const double GroundSensitivity = 2.0;

    /// <summary>
    /// The jammer's load on the radar at <paramref name="range"/>: the jammer's
    /// received power relative to the radar's noise floor. The jammer's signal decays
    /// as 1/R^2, so the load falls as the target closes; it scales with the jammer's
    /// power and the radar's sensitivity. Zero without a jammer (or at zero range).
    /// </summary>
    public static double Load(double range, double jammerPower, double sensitivity)
    {
        if (jammerPower <= 0 || range <= 0) return 0.0;
        var r = ReferenceRange / range;
        return sensitivity * (jammerPower / ReferencePower) * r * r;
    }

    /// <summary>
    /// The burn-through radius: the radar's effective detection range against a target
    /// carrying a jammer of <paramref name="jammerPower"/>. Detection requires the
    /// return to beat the combined floor (noise + jamming); the return falls off as
    /// 1/R^4, the jamming as 1/R^2, so there is a single radius inside which the return
    /// still wins. <paramref name="unjammedRange"/> is the radar's range against the
    /// same target *without* jamming (RCS, aspect, altitude, clutter, and weather
    /// already folded in). Without a jammer this is the identity; with one it is
    /// always &lt;= it, shrinking as the jammer's power grows.
    /// </summary>
    public static double BurnThroughRange(double unjammedRange, double jammerPower, double sensitivity)
    {
        if (jammerPower <= 0 || unjammedRange <= 0) return unjammedRange;
        // c = the load at the unjammed range. Detection: (R0/R)^4 > 1 + c*(R0/R)^2.
        // With x = (R0/R)^2: x^2 > 1 + c*x, whose positive root is (c + √(c^2+4))/2.
        var c = Load(unjammedRange, jammerPower, sensitivity);
        var x = (c + Math.Sqrt(c * c + 4.0)) / 2.0;
        return unjammedRange / Math.Sqrt(x);
    }

    /// <summary>
    /// The quality factor for a total jamming <paramref name="load"/> on the receiver
    /// (1.0 = no degradation). The radar's clutter/MTI processing resists the jamming,
    /// so the confidence falls with the square root of the load - more slowly than the
    /// raw SNR. (The load is a power ratio, so it is clamped to >= 0: invalid inputs
    /// cannot push the factor above 1.0 or make it NaN.)
    /// </summary>
    public static double QualityFactor(double load)
    {
        return 1.0 / Math.Sqrt(1.0 + Math.Max(0.0, load));
    }

    /// <summary>
    /// The quality factor: how much the jamming degrades the *quality* of a track at
    /// <paramref name="range"/> (1.0 = no degradation). The radar's clutter/MTI
    /// processing resists the jamming, so the confidence falls with the square root
    /// of the load - more slowly than the raw SNR, but the load grows as 1/R^2, so a
    /// jammed track is worst close in and recovers toward the unjammed quality as
    /// the target crosses the jammer's envelope.
    /// </summary>
    public static double QualityFactor(double range, double jammerPower, double sensitivity)
    {
        return QualityFactor(Load(range, jammerPower, sensitivity));
    }
}

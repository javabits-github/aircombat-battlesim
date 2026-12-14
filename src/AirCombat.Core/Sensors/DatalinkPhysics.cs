namespace AirCombat.Core.Sensors;

/// <summary>
/// The physics of the tactical datalink (T3.2(e)). Replaces the pre-T3.2(e) ideal link
/// (a shared contact arrived instantly, at the sharer's full quality, from any distance)
/// with a range-limited one.
///
/// A shared track is only as good as the link that carried it: the further the target
/// is from the receiver, the fainter and more uncertain the track - the link's
/// processing gain holds the quality at full out to a working range, and beyond that
/// the quality falls toward zero as the inverse square of the range ratio (the same
/// shape as the jammer's 1/R^2 load, so a far track and a jammed track degrade in the
/// same smooth, bounded way). The picture also arrives <see cref="Latency"/> seconds
/// late: a shared contact is the faction's picture as it was then, so its position is
/// stale by that much (a target at 300 m/s is 300 m further on).
///
/// The model is a pure function of the geometry - no RNG - so it is deterministic by
/// construction (the same inputs give the same picture on every run).
/// </summary>
public static class DatalinkPhysics
{
    /// <summary>
    /// The link's one-way latency (seconds): a shared contact is the faction's picture
    /// as it was this long ago - the time for a track to be formatted, transmitted, and
    /// received. (A real tactical data link's round trip is of this order; one-way is
    /// what a receiver experiences.)
    /// </summary>
    public const double Latency = 1.0;

    /// <summary>
    /// The range (m) at which the link-quality factor has fallen to 1/2: the scale of
    /// the quality falloff. Chosen so that across a 400 km battle box a corner-to-
    /// corner shared track is strongly degraded (x0.2) but not annihilated - a far
    /// track is a faint, uncertain one the pilot can see but usually cannot launch on.
    /// </summary>
    public const double HalfRange = 200_000.0;

    /// <summary>
    /// The link-quality factor: how much the datalink degrades a shared track
    /// <paramref name="range"/> from the receiver (1.0 = no degradation). The link's
    /// processing gain holds the quality at full out to a working range, then it falls
    /// as the inverse square of the range ratio - 1.0 at 0, 1/2 at
    /// <see cref="HalfRange"/>, monotonically toward 0 (never below it, so a shared
    /// contact is degraded, never annihilated or negative).
    /// </summary>
    public static double QualityFactor(double range)
    {
        var r = Math.Max(0.0, range) / HalfRange;
        return 1.0 / (1.0 + r * r);
    }
}

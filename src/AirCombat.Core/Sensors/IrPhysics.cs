using AirCombat.Core.Vectors;

namespace AirCombat.Core.Sensors;

/// <summary>
/// Shared infrared-search (IRST) physics terms for T2.4(a): the target's infrared
/// signature as a function of aspect and altitude. Both are pure functions of the
/// sensor-target geometry — no RNG — so they keep the simulation deterministic. The
/// air sensor applies them to the observer's IRST range; the signature is a property
/// of the *target* (like RCS), so it uses the true geometry, while what is *reported*
/// (the noisy position) stays honest.
/// </summary>
public static class IrPhysics
{
    /// <summary>
    /// The infrared signature factor for a target at the given aspect angle (rad,
    /// 0 = dead ahead of the target, ±π = dead astern): linear interpolation between
    /// the front (0.4), side (0.7), and rear (1.0) anchors. The engine exhaust plume
    /// is the dominant infrared source and points astern, so a target is hottest from
    /// behind and coolest nose-on — the mirror image of a stealth airframe's radar
    /// signature, which is why IRST sees through stealth while RCS shrinks radar.
    /// </summary>
    public static double AspectFactor(double aspect)
    {
        // Same anchor structure as AircraftModel.RcsAt: front → side → rear.
        const double Front = 0.4, Side = 0.7, Rear = 1.0;
        var theta = Math.Abs(MathUtil.WrapAngle(aspect)); // 0..π
        var halfPi = Math.PI / 2;
        return theta < halfPi
            ? Front + (Side - Front) * (theta / halfPi)
            : Side + (Rear - Side) * ((theta - halfPi) / halfPi);
    }

    /// <summary>
    /// The infrared signature factor for a target at the given altitude above ground (m):
    /// 1 − 0.4·e^(−AGL/3000). A target near the ground blends into the warm ground
    /// background (and the dust/haze layer), cutting its detectable range to 0.6×;
    /// above ~10 km the factor is ≈ 1 (the cold sky is a clean background). Negative AGL
    /// (a target below the local terrain — invalid) clamps to the surface value rather
    /// than amplifying the signature.
    /// </summary>
    public static double AltitudeFactor(double agl) =>
        1.0 - 0.4 * Math.Exp(-Math.Max(0.0, agl) / 3000.0);
}

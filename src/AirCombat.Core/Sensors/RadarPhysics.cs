namespace AirCombat.Core.Sensors;

/// <summary>
/// Shared radar-physics terms for T2.3(b): the Doppler (MTI) notch and ground clutter.
/// Both are pure functions of the sensor-target geometry — no RNG — so they keep the
/// simulation deterministic. The air sensor applies the look-down-gated notch plus the
/// (unconditional) clutter factor; the ground sensor applies the same notch scaled by
/// the clutter factor, because a ground radar's beam only passes through ground clutter
/// when the target is close to the ground.
/// </summary>
public static class RadarPhysics
{
    /// <summary>
    /// Half-width of the Doppler notch (m/s): a target whose radial (line-of-sight)
    /// velocity is within ±30 m/s of zero is crossing the beam. A radar's clutter/MTI
    /// processing suppresses ground clutter by filtering out near-zero-Doppler returns,
    /// and in doing so rejects real targets that cross the beam slowly. (Roadmap: 30–60
    /// m/s; the lower end keeps the notch narrow enough that a closing or opening target
    /// at combat speed is never rejected.)
    /// </summary>
    public const double NotchWidth = 30.0;

    /// <summary>
    /// The air-radar notch multiplier: when the radar looks down (the target below the
    /// observer, so the beam passes through ground clutter) and the target is in the
    /// notch, the clutter/MTI processing cuts the detection range to a quarter
    /// (roadmap: 0.15–0.3; the midpoint).
    /// </summary>
    public const double NotchFactor = 0.25;

    /// <summary>Whether a target with the given radial (line-of-sight) velocity, m/s, is inside the Doppler notch.</summary>
    public static bool InNotch(double radialVelocity) =>
        Math.Abs(radialVelocity) <= NotchWidth;

    /// <summary>
    /// The ground-clutter range factor for a target at the given altitude above ground
    /// (m): 1 − 0.7·e^(−AGL/200). A target at the surface sits in the clutter
    /// (× 0.3 range); above ~1 km AGL the beam is essentially clutter-free (≈ 1). The
    /// 200 m decay length is the altitude at which the clutter contribution falls to 1/e.
    /// Negative AGL (a target below the local terrain — invalid) clamps to the surface
    /// value rather than amplifying the clutter.
    /// </summary>
    public static double ClutterFactor(double agl) =>
        1.0 - 0.7 * Math.Exp(-Math.Max(0.0, agl) / 200.0);
}

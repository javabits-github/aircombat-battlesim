using AirCombat.Core.Vectors;

namespace AirCombat.Core.Sensors;

/// <summary>
/// Shared infrared-search (IRST) physics terms for T2.4(a): the target's infrared
/// signature as a function of aspect and altitude. Both are pure functions of the
/// sensor-target geometry - no RNG - so they keep the simulation deterministic. The
/// air sensor applies them to the observer's IRST range; the signature is a property
/// of the *target* (like RCS), so it uses the true geometry, while what is *reported*
/// (the noisy position) stays honest.
/// </summary>
public static class IrPhysics
{
    /// <summary>
    /// The infrared signature factor for a target at the given aspect angle (rad,
    /// 0 = dead ahead of the target, +/-π = dead astern): linear interpolation between
    /// the front (0.4), side (0.7), and rear (1.0) anchors. The engine exhaust plume
    /// is the dominant infrared source and points astern, so a target is hottest from
    /// behind and coolest nose-on - the mirror image of a stealth airframe's radar
    /// signature, which is why IRST sees through stealth while RCS shrinks radar.
    /// </summary>
    public static double AspectFactor(double aspect)
    {
        // Same anchor structure as AircraftModel.RcsAt: front -> side -> rear.
        const double Front = 0.4, Side = 0.7, Rear = 1.0;
        var theta = Math.Abs(MathUtil.WrapAngle(aspect)); // 0..π
        var halfPi = Math.PI / 2;
        return theta < halfPi
            ? Front + (Side - Front) * (theta / halfPi)
            : Side + (Rear - Side) * ((theta - halfPi) / halfPi);
    }

    /// <summary>
    /// The infrared signature factor for a target at the given altitude above ground (m):
    /// 1 - 0.4*e^(-AGL/3000). A target near the ground blends into the warm ground
    /// background (and the dust/haze layer), cutting its detectable range to 0.6x;
    /// above ~10 km the factor is ~ 1 (the cold sky is a clean background). Negative AGL
    /// (a target below the local terrain - invalid) clamps to the surface value rather
    /// than amplifying the signature.
    /// </summary>
    public static double AltitudeFactor(double agl) =>
        1.0 - 0.4 * Math.Exp(-Math.Max(0.0, agl) / 3000.0);

    /// <summary>
    /// The IR signature aspect angle (rad, T4.3(b)): the angle between the <b>target's
    /// heading</b> and the bearing <b>from the target to the observer</b>. 0 = the observer
    /// is dead ahead of the target (its nose faces the observer - the coolest signature);
    /// +/-π = the observer is dead astern (the exhaust plume faces the observer - the
    /// hottest). This is the same angle the air sensor computes for the RCS aspect and the
    /// IRST signature; it is a property of the target-as-seen geometry, so the caller feeds
    /// it whatever positions it is honest about (the true ones for a passive sensor, the
    /// estimated ones for a launch gate). Feed it through <see cref="AspectFactor"/> to get
    /// the signature strength.
    /// </summary>
    public static double SignatureAspect(Vec3 observerPos, Vec3 targetPos, double targetHeading) =>
        MathUtil.WrapAngle(Vec3.HeadingOf(observerPos - targetPos) - targetHeading);

    /// <summary>
    /// The IR seeker's lock range (m) against a target at the given signature aspect
    /// (T4.3(b)): the seeker's best-aspect (rear) lock range scaled by the target's IR
    /// signature strength (<see cref="AspectFactor"/>) and the weather. An IR seeker can
    /// only resolve the target's heat signature out to the range its optics reach - and
    /// that reach shrinks as the aspect turns to the cold nose (0.4x) and grows to the
    /// exhaust (1.0x). This is the launch-gate term that keeps a head-on IR shot inside
    /// the seeker's real acquisition envelope; the launch gate reads it on the sensor
    /// estimate (honest sensing).
    /// </summary>
    public static double SeekerLockRange(double lockRange, double sigAspect, double weatherFactor) =>
        lockRange * AspectFactor(sigAspect) * weatherFactor;
}

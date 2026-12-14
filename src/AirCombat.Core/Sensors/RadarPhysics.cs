namespace AirCombat.Core.Sensors;

/// <summary>
/// Shared radar-physics terms: the Doppler (MTI) notch and ground clutter (T2.3(b)), plus
/// the scan ripple and the track confirmation (C7). All are pure functions of the
/// sensor-target geometry, the scan clock, and the track's history - no RNG - so they keep
/// the simulation deterministic. The air sensor applies the look-down-gated notch plus the
/// (unconditional) clutter factor; the ground sensor applies the same notch scaled by
/// the clutter factor, because a ground radar's beam only passes through ground clutter
/// when the target is close to the ground. The C7 terms ride the radar contact *quality*
/// on both paths (the scan ripple oscillates with the beam's azimuth relative to the
/// target; the confirmation grows with the track's held time); the detection *membership*
/// (the range / LOS gates) is untouched - a radar keeps its track file across scans.
/// </summary>
public static class RadarPhysics
{
    /// <summary>
    /// Half-width of the Doppler notch (m/s): a target whose radial (line-of-sight)
    /// velocity is within +/-30 m/s of zero is crossing the beam. A radar's clutter/MTI
    /// processing suppresses ground clutter by filtering out near-zero-Doppler returns,
    /// and in doing so rejects real targets that cross the beam slowly. (Roadmap: 30-60
    /// m/s; the lower end keeps the notch narrow enough that a closing or opening target
    /// at combat speed is never rejected.)
    /// </summary>
    public const double NotchWidth = 30.0;

    /// <summary>
    /// The air-radar notch multiplier: when the radar looks down (the target below the
    /// observer, so the beam passes through ground clutter) and the target is in the
    /// notch, the clutter/MTI processing cuts the detection range to a quarter
    /// (roadmap: 0.15-0.3; the midpoint).
    /// </summary>
    public const double NotchFactor = 0.25;

    /// <summary>Whether a target with the given radial (line-of-sight) velocity, m/s, is inside the Doppler notch.</summary>
    public static bool InNotch(double radialVelocity) =>
        Math.Abs(radialVelocity) <= NotchWidth;

    /// <summary>
    /// The ground-clutter range factor for a target at the given altitude above ground
    /// (m): 1 - 0.7*e^(-AGL/200). A target at the surface sits in the clutter
    /// (x 0.3 range); above ~1 km AGL the beam is essentially clutter-free (~ 1). The
    /// 200 m decay length is the altitude at which the clutter contribution falls to 1/e.
    /// Negative AGL (a target below the local terrain - invalid) clamps to the surface
    /// value rather than amplifying the clutter.
    /// </summary>
    public static double ClutterFactor(double agl) =>
        1.0 - 0.7 * Math.Exp(-Math.Max(0.0, agl) / 200.0);

    // --- C7: the scan ripple and the track confirmation -------------------------------
    //
    // A real pulse-Doppler radar sweeps its volume on a fixed rotation and folds each
    // pass's measurements into a track file: the fire-control solution for a target is
    // only as fresh as the last beam dwell, and it converges the longer the track is
    // held. These two terms put that behaviour on the radar contact quality (the launch
    // gate's input) without touching detection membership - a radar does not lose a
    // detected target between scans, it holds a (slightly staler, slightly less
    // converged) track on it.

    /// <summary>
    /// The scan period (s): one full 360° azimuth rotation of the search beam (C7). A
    /// modern fighter's search radar rotates in a few seconds; 4 s is the middle of the
    /// documented range. The ripple period is exactly this - the quality of a held track
    /// oscillates once per rotation.
    /// </summary>
    public const double ScanPeriod = 4.0;

    /// <summary>
    /// The scan-ripple depth (C7): the fire-control quality dips by this fraction when
    /// the beam is on the far side of the sky from the target (x 0.75 at the deepest
    /// point), and is untouched when the beam dwells on the target's azimuth. The dip is
    /// a cosine in the beam-target azimuth difference - smooth, no cliff - so the
    /// picture flickers rather than blinks.
    /// </summary>
    public const double ScanDepth = 0.25;

    /// <summary>
    /// The maximum confirmation bonus (C7): a radar track held continuously for a long
    /// time earns up to +30% quality - the velocity/position solution has converged, so
    /// the track is a better weapons-grade solution than a fresh acquisition. The
    /// confirmation saturates smoothly (exponentially) with the held time.
    /// </summary>
    public const double ConfirmBonus = 0.30;

    /// <summary>
    /// The confirmation time constant (s, C7): the held time at which the confirmation
    /// reaches 1 - 1/e ~ 63% of its bonus. 6 s - a track confirmed for ~15 s is
    /// essentially fully converged.
    /// </summary>
    public const double ConfirmTau = 6.0;

    /// <summary>
    /// The confirmation hold gap (s, C7): a fix gap longer than this means the track was
    /// lost (masked, out of range) and re-acquired - the confirmation restarts from zero
    /// (a real radar re-confirms a re-acquired track from scratch). Shorter gaps (a
    /// missed scan, a jittery fix) keep the accumulated confirmation.
    /// </summary>
    public const double ConfirmHoldGap = 0.5;

    /// <summary>
    /// The scan-ripple factor (C7) for a target at the given azimuth (rad, the heading
    /// convention: 0 = north, clockwise) as seen by the radar of the given observer id
    /// at the given sim time: 1.0 when the beam dwells on the target, dipping to
    /// 1 - <see cref="ScanDepth"/> on the far side, cosine-smooth in between. The beam's
    /// azimuth advances one full turn per <see cref="ScanPeriod"/>; each observer's scan
    /// starts at its own phase (a golden-ratio fraction of its id - deterministic, no
    /// RNG, and well spread across ids, so no two radars sweep in lockstep). A pure
    /// function of (time, observer, azimuth) - deterministic.
    /// </summary>
    public static double ScanFactor(double time, int observerId, double targetAzimuth)
    {
        // The beam's azimuth, wrapped to one turn (the phase grows without bound over a
        // long battle; wrapping keeps the cosine's argument small and exact).
        var phase = (time / ScanPeriod + PhaseOffset(observerId)) % 1.0;
        var beamAzimuth = 2.0 * Math.PI * phase;
        var delta = beamAzimuth - targetAzimuth;
        // cos(delta) = 1 when the beam is on the target (factor 1.0), -1 on the far side
        // (factor 1 - depth): the smooth dip between the two.
        return 1.0 - ScanDepth * (1.0 - Math.Cos(delta)) / 2.0;
    }

    /// <summary>
    /// The per-observer scan phase offset (C7): a golden-ratio fraction of the observer
    /// id. Deterministic (no RNG) and well spread across consecutive ids.
    /// </summary>
    private static double PhaseOffset(int observerId) =>
        (observerId * 0.6180339887498949) % 1.0;

    /// <summary>
    /// The confirmation factor (C7) for a track held for the given time (s): 1.0 for a
    /// fresh acquisition, rising smoothly (1 - e^(-t/τ)) to 1 + <see cref="ConfirmBonus"/>
    /// as the track's solution converges. Negative (invalid) held times clamp to the
    /// fresh value. A pure function - deterministic.
    /// </summary>
    public static double ConfirmationFactor(double heldSeconds) =>
        1.0 + ConfirmBonus * (1.0 - Math.Exp(-Math.Max(0.0, heldSeconds) / ConfirmTau));
}

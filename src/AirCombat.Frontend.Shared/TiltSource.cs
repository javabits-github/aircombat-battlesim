namespace AirCombat.Frontend.Shared;

/// <summary>
/// The tilt source (iOS M2 - <c>frontend-shared-core.md</c> section the two-consumer rule:
/// "gamepad first, CoreMotion tilt second"): converts an aircraft-frame attitude - the roll
/// and pitch the device's motion sensors report, in the sim's own conventions (roll + = right
/// wing down, pitch + = nose up) - into the raw <see cref="InputSample"/> slots the
/// <see cref="InputMapper"/> already speaks (LeftStickX = turn, LeftStickY = climb). The tilt
/// rig is just another source filling the same sample: one binding model, one shaping point,
/// one M1 seam - the W2 contract's "iOS adopts: CoreMotion tilt fills the same slots".
///
/// <para><b>What this is not:</b> no dead zone, no gain, no smoothing, no sign flip. Those are
/// the <see cref="InputMapper"/>'s job (the binding's shaping fields), and keeping them out of
/// here means the tilt rig feels like the gamepad through the same profile - the two sources
/// cannot drift. This class owns only the physical half: the neutral pose (calibration), the
/// full-scale angle, and the wrap + clamp to [-1, 1]. The sign convention here is the sim's
/// (right bank = right turn, nose up = climb); a device whose motion axes read the other way
/// is corrected in its glue or in the binding's <see cref="InputBinding.Invert"/>, never here.</para>
///
/// <para><b>Calibration:</b> <see cref="Calibrate"/> captures the current attitude as the
/// neutral pose - the pilot holds the device comfortably, taps calibrate, and from then on only
/// the *delta* from that pose commands. Deltas wrap to [-180, 180) degrees, so a pose captured
/// near the horizon's wrap seam (roll 170° vs. -170°) still takes the short way around.
/// Uncalibrated, the neutral is level flight (0, 0) - the natural starting pose.</para>
/// </summary>
public sealed class TiltSource
{
    /// <summary>The default full-scale angle (degrees): the tilt from neutral that commands full deflection.</summary>
    public const double DefaultFullScaleDeg = 30.0;

    /// <summary>The smallest sensible full-scale angle (below this the axis is noise-prone - and the divisor stays nonzero).</summary>
    public const double MinFullScaleDeg = 1.0;

    /// <summary>The largest sensible full-scale angle (beyond a right angle the "tilt" is no longer a tilt).</summary>
    public const double MaxFullScaleDeg = 90.0;

    private double _neutralRollDeg;
    private double _neutralPitchDeg;
    private double _fullScaleDeg = DefaultFullScaleDeg;

    /// <summary>Whether <see cref="Calibrate"/> has captured a neutral pose (else the neutral is level flight).</summary>
    public bool IsCalibrated { get; private set; }

    /// <summary>
    /// The full-scale angle in degrees: the tilt from neutral that commands a full slot value
    /// (±1). Clamped to [<see cref="MinFullScaleDeg"/>, <see cref="MaxFullScaleDeg"/>] on set -
    /// a nonsensical scale (a zero divisor, or a "tilt" past a right angle) cannot erase the
    /// control. A NaN write keeps the current value.
    /// </summary>
    public double FullScaleDeg
    {
        get => _fullScaleDeg;
        set
        {
            if (!double.IsNaN(value))
            {
                _fullScaleDeg = Math.Clamp(value, MinFullScaleDeg, MaxFullScaleDeg);
            }
        }
    }

    /// <summary>
    /// Captures the current attitude as the neutral pose: from now on only the delta from
    /// (<paramref name="rollDeg"/>, <paramref name="pitchDeg"/>) commands. Call it while the
    /// device sits in the pose the pilot wants as "straight and level" (the calibrate tap).
    /// A non-finite component is stored as 0 (the glitch guard, as in <see cref="Fill"/>).
    /// </summary>
    public void Calibrate(double rollDeg, double pitchDeg)
    {
        _neutralRollDeg = double.IsFinite(rollDeg) ? rollDeg : 0.0;
        _neutralPitchDeg = double.IsFinite(pitchDeg) ? pitchDeg : 0.0;
        IsCalibrated = true;
    }

    /// <summary>
    /// Fills the sample's two tilt slots from the device's attitude: LeftStickX = turn,
    /// LeftStickY = climb (+1 = the neutral-plus-full-deflection bank / pitch delta, in the
    /// sim's signs: right bank commands right, nose up commands climb). <b>Only these two slots
    /// are written</b> - the front-end's other slots (weapon touches, app edges, the throttle)
    /// survive the fill. Each delta wraps to [-180, 180) degrees, divides by
    /// <see cref="FullScaleDeg"/>, and clamps to ±1. A non-finite attitude reads as neutral (0)
    /// on its axis - a sensor glitch must not poison the sample (the mapper's shaping would
    /// carry a NaN into every downstream command).
    /// </summary>
    public void Fill(InputSample sample, double rollDeg, double pitchDeg)
    {
        ArgumentNullException.ThrowIfNull(sample);

        var rollDelta = double.IsFinite(rollDeg) ? WrapDeltaDeg(rollDeg - _neutralRollDeg) : 0.0;
        var pitchDelta = double.IsFinite(pitchDeg) ? WrapDeltaDeg(pitchDeg - _neutralPitchDeg) : 0.0;

        sample[ControlSlot.LeftStickX] = Math.Clamp(rollDelta / _fullScaleDeg, -1.0, 1.0);
        sample[ControlSlot.LeftStickY] = Math.Clamp(pitchDelta / _fullScaleDeg, -1.0, 1.0);
    }

    /// <summary>
    /// Wraps an angle delta to [-180, 180) - the short way around the circle. The +180° tie
    /// folds to -180° (a half-turn is direction-ambiguous; either fold is a valid "short way",
    /// and one fold keeps the range half-open so the mapping stays single-valued).
    /// </summary>
    private static double WrapDeltaDeg(double deltaDeg)
    {
        var wrapped = Math.IEEERemainder(deltaDeg, 360.0);
        return wrapped >= 180.0 ? wrapped - 360.0 : wrapped;
    }
}
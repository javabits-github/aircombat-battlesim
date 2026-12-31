using AirCombat.Frontend.Shared;
using CoreMotion;
using Foundation;

namespace AirCombat.iOS;

/// <summary>
/// The CoreMotion glue (iOS M3 - <c>docs/ios-cockpit-takeover.md</c>): the phone as a stick.
/// Runs the device-motion updates on a serial background queue and publishes an immutable
/// gravity snapshot the frame pump reads - a poll, never a push: the sim's determinism is
/// untouched (the applied values ride the M1 input log per tick, exactly as the gamepad's do).
///
/// <para><b>Why gravity, not attitude:</b> the naive "phone as a stick" mapping - CoreMotion's
/// <c>CMAttitude.Roll/Pitch</c> onto the two stick slots - is wrong for a landscape app: the
/// attitude's roll/pitch/yaw are fixed to the device's <b>portrait</b> axes, so in landscape the
/// pilot's bank gesture reads as CoreMotion <i>yaw</i> and the pitch gesture as <i>roll</i> -
/// the controls come out scrambled (tilt fwd = turn, tilt sideways = climb). The gravity vector
/// (<see cref="CMDeviceMotion.Gravity"/>, always provided, no reference frame needed) is in the
/// device's frame regardless of how the device is held, and the two stick gestures decompose
/// out of it cleanly for <b>any</b> holding orientation:</para>
///
/// <list type="bullet">
/// <item><description>The screen-up axis <c>s</c> in the device frame comes from the calibrated
/// neutral pose: <c>s = round(-g_neutral)</c> to the nearest lateral axis (landscape-left reads
/// <c>+x</c>, landscape-right <c>-x</c>, portrait <c>+y</c> - the UI auto-rotates within the
/// supported landscape pair, so the neutral's "up" is the screen's up). <c>r = s x z</c> is the
/// screen-right axis.</description></item>
/// <item><description><b>Bank</b> (right edge down = +, the sim's roll sign) =
/// <c>asin(clamp((g - g_neutral) . r))</c>; <b>pitch</b> (nose up = +) =
/// <c>asin(clamp(-(g - g_neutral).z))</c>. Both exact for a pure gesture (the projection is the
/// gesture's sine) and a good approximation for combined ones; clamped so a wild gesture (or a
/// glitch) saturates instead of poisoning the sample.</description></item>
/// </list>
///
/// <para><b>Calibration:</b> the first live snapshot of a stream captures an implicit neutral
/// (the pose the app launched in - the stick flies out of the box). The CAL tap re-captures it
/// explicitly (the pilot's comfortable hold becomes "straight and level"). The screen-up axis is
/// re-derived from each capture, so rotating the device between grips (the interface flips
/// landscape-left <-> landscape-right) and tapping CAL again re-anchors the bank sign; pitch
/// never depends on that axis, so climb is correct even before the re-capture. A neutral captured
/// flat on a table leaves the axis ambiguous - the previous one stands (the default,
/// landscape-left); the gestures from a flat pose are ambiguous anyway.</para>
///
/// <para>The angles land on the shared <see cref="TiltSource"/> (the two-consumer rule's second
/// source: the mapper's slots, the mapper's shaping - the tilt rig cannot drift from the
/// gamepad). The deltas ride TiltSource's wrap + full-scale division + clamp; MotionInput owns
/// the physical half (the neutral pose, the axis derivation, the sign convention). Lifecycle:
/// <see cref="Start"/> runs from the window attach (a no-op on the simulator, where
/// <see cref="CMMotionManager.DeviceMotionAvailable"/> is false - the on-screen stick is the
/// source there); <see cref="EnsureRunning"/> self-heals a background suspend (the manager drops
/// its updates while suspended; the pump asks every frame); <see cref="Stop"/> runs from the
/// window detach. The snapshot carries its stamp and reads as absent once stale
/// (<see cref="StaleAfterSeconds"/>): a resumed app's dead sensor degrades to the stick /
/// neutral, never to a stale command.</para>
/// </summary>
public sealed class MotionInput
{
    /// <summary>The update rate: the plan's ~60 Hz attitude; the sensor fusion resamples to it.</summary>
    private const double UpdateIntervalSeconds = 1.0 / 60.0;

    /// <summary>
    /// How old a snapshot may get before it reads as absent: 60 Hz updates age ~17 ms, so a
    /// second of silence means the sensor is gone (a suspended app, a dead stream).
    /// </summary>
    private const double StaleAfterSeconds = 1.0;

    /// <summary>
    /// How upright a neutral capture must be for the screen-up axis to be re-derived from it:
    /// below this, "-gravity" points mostly along the screen normal (a flat or near-flat hold)
    /// and the lateral axis is ambiguous - the previous axis stands.
    /// </summary>
    private const double UprightThreshold = 0.7;

    private readonly CMMotionManager _motion = new();
    private readonly NSOperationQueue _queue = new() { MaxConcurrentOperationCount = 1 };
    private readonly TiltSource _tilt = new();

    // The latest gravity, swapped by reference on the motion queue (an immutable record:
    // the pump's read is one atomic field load - no lock, no torn state). Normalized: the
    // units (m/s^2 or g) do not matter - only the direction.
    private MotionSnapshot? _snapshot;

    // The calibrated neutral gravity (device frame, normalized) + the screen-up axis it implies
    // (device-frame x/y of s). All of this state is main-thread (the pump fills, CAL taps);
    // only _snapshot crosses threads.
    private MotionSnapshot? _neutral;
    private double _screenUpX = 1.0; // the landscape-left default until a capture says otherwise
    private double _screenUpY;
    private bool _isCalibrated;

    /// <summary>One gravity sample: the device's "down" direction in the device frame, normalized, stamped for the staleness guard.</summary>
    private readonly record struct MotionSnapshot(double Gx, double Gy, double Gz, DateTime AtUtc);

    /// <summary>Whether the device has the sensors device motion needs (false on the simulator - the stick is the source).</summary>
    public bool IsAvailable => _motion.DeviceMotionAvailable;

    /// <summary>Whether the update stream is running right now.</summary>
    public bool IsRunning => _motion.DeviceMotionActive;

    /// <summary>Whether the CAL tap has captured an explicit neutral pose (else the implicit launch-pose neutral flies).</summary>
    public bool IsCalibrated => _isCalibrated;

    /// <summary>Whether a live gravity is available right now (the steering status reads this).</summary>
    public bool HasLiveAttitude => Live is not null;

    /// <summary>The live gravity, or null when there is none: the simulator, a stopped stream, and a stale snapshot all read as absent.</summary>
    private MotionSnapshot? Live
    {
        get
        {
            var snapshot = _snapshot;
            if (snapshot is null)
            {
                return null;
            }

            var age = DateTime.UtcNow - snapshot.Value.AtUtc;
            return age.TotalSeconds <= StaleAfterSeconds ? snapshot : null;
        }
    }

    /// <summary>Starts the update stream (a no-op when the sensors are absent or it already runs).</summary>
    public void Start()
    {
        if (!_motion.DeviceMotionAvailable || _motion.DeviceMotionActive)
        {
            return;
        }

        // No attitude reference frame needed: CMDeviceMotion.Gravity is always provided (the
        // frame is only required for .Attitude - the naive mapping this class deliberately
        // does not use).
        _motion.DeviceMotionUpdateInterval = UpdateIntervalSeconds;
        _motion.StartDeviceMotionUpdates(_queue, OnMotion);
    }

    /// <summary>Stops the update stream and drops the snapshot (the window detach). The neutral
    /// pose survives (the pump re-attaches on re-attach without losing the pilot's anchor).</summary>
    public void Stop()
    {
        _motion.StopDeviceMotionUpdates();
        _snapshot = null;
    }

    /// <summary>
    /// Self-heals a background suspend: the frame pump calls this every flying frame; a stream
    /// the system dropped while the app was suspended restarts here (the property reads are the
    /// whole cost when it already runs).
    /// </summary>
    public void EnsureRunning()
    {
        if (IsAvailable && !IsRunning)
        {
            Start();
        }
    }

    /// <summary>
    /// Captures the current gravity as the neutral pose (the CAL tap): from then on only the
    /// delta from this pose commands, and the screen-up axis is re-derived from the new pose.
    /// A no-op without a live snapshot (the simulator, or a stale sensor) - there is nothing
    /// honest to capture.
    /// </summary>
    public void Calibrate()
    {
        if (Live is { } snapshot)
        {
            CaptureNeutral(snapshot);
            _isCalibrated = true;
        }
    }

    /// <summary>
    /// Fills the sample's two tilt slots from the live gravity: bank -> LeftStickX (turn),
    /// pitch -> LeftStickY (climb), both deltas from the neutral pose in the sim's signs
    /// (right bank = right turn, nose up = climb). <b>Only those two slots are written</b> -
    /// the stick / weapon / app slots survive the fill. Without a live snapshot the sample is
    /// left untouched (the stick fills, or the slots stay neutral).
    /// </summary>
    public void FillSample(InputSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (Live is not { } snapshot)
        {
            return; // no honest data - the slots keep whatever the stick wrote (or zero)
        }

        var neutral = _neutral is { } captured ? captured : CaptureNeutral(snapshot);

        var dx = snapshot.Gx - neutral.Gx;
        var dy = snapshot.Gy - neutral.Gy;
        var dz = snapshot.Gz - neutral.Gz;

        // r = s x z = (sy, -sx, 0); bank = asin(dg . r), pitch = asin(-dg.z). The clamps keep
        // a wild gesture (or a sensor glitch) inside asin's domain - saturation, not NaN.
        var bankProj = _screenUpY * dx - _screenUpX * dy;
        var pitchProj = -dz;
        var bankDeg = Math.Asin(Math.Clamp(bankProj, -1.0, 1.0)) * HudMath.DegPerRad;
        var pitchDeg = Math.Asin(Math.Clamp(pitchProj, -1.0, 1.0)) * HudMath.DegPerRad;

        _tilt.Fill(sample, bankDeg, pitchDeg);
    }

    /// <summary>
    /// Captures <paramref name="snapshot"/> as the neutral and re-derives the screen-up axis:
    /// "-gravity" points up in the device frame; for an upright-ish hold it is within ~46
    /// degrees of a lateral axis, so round to the nearest one (the sign carries the axis,
    /// the other component stays 0 - the screen's up is a device axis, not an arbitrary
    /// direction). Returns the captured snapshot (the caller's neutral for this frame).
    /// </summary>
    private MotionSnapshot CaptureNeutral(MotionSnapshot snapshot)
    {
        _neutral = snapshot;

        var upX = -snapshot.Gx;
        var upY = -snapshot.Gy;
        var upZ = -snapshot.Gz;
        if (Math.Abs(upZ) < UprightThreshold)
        {
            var x = Math.Abs(upX) >= Math.Abs(upY);
            _screenUpX = x ? Math.Sign(upX) : 0.0;
            _screenUpY = x ? 0.0 : Math.Sign(upY);
        }

        // A flat (or near-flat) neutral leaves the axis ambiguous - the previous one stands.
        return snapshot;
    }

    // The motion queue's handler: one immutable swap per update, nothing else (the normalization,
    // the axis derivation, and the shaping happen on the pump's side, where the dt and the
    // sample live).
    private void OnMotion(CMDeviceMotion? data, NSError? error)
    {
        if (data?.Gravity is not { } gravity)
        {
            return;
        }

        var mag = Math.Sqrt(gravity.X * gravity.X + gravity.Y * gravity.Y + gravity.Z * gravity.Z);
        if (mag < 0.01)
        {
            return; // a dead sensor reads as absent, never as a command
        }

        _snapshot = new MotionSnapshot(gravity.X / mag, gravity.Y / mag, gravity.Z / mag, DateTime.UtcNow);
    }
}
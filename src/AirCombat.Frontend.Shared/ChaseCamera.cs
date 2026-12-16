using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The 3D view's external chase camera (W4 - phase 1 of the shared 3D-view concept,
/// <c>frontend-shared-core.md</c>: "external chase camera on the player's jet"; the camera
/// math - smooth follow, look-ahead - is shared pure logic so both frontends' views move the
/// same way, and W6's camera modes - orbit, tower, cinematic slew - extend this one class).
///
/// <para><b>The model:</b> the camera holds a position behind and above the jet (the offsets
/// widen with speed, so a fast jet gets a wider frame) and eases toward that slot with an
/// exponential follow (frame-rate independent: the easing factor is <c>1 - e^(-dt * stiffness)</c>);
/// it looks at a lead point ahead of the jet along its flight path, so the view leads the turn
/// instead of lagging it. The up axis is world up - the camera does not roll with the jet in
/// phase 1 (a rolled jet reads correctly from outside; a rolling camera would disorient).</para>
///
/// <para><b>Honest sensing holds:</b> the camera only ever rides the player's own jet (the
/// platform feeds it that jet's state); it leaks nothing the cockpit does not already show.
/// Ground clearance is the platform's clamp (<see cref="ClampAbove"/> - the platform owns the
/// terrain query); this class stays a pure function of the jet's state + elapsed time.</para>
/// </summary>
public sealed class ChaseCamera
{
    /// <summary>The follow stiffness (1/s): higher = the camera hugs its slot tighter.</summary>
    public const double Stiffness = 6.0;

    private static readonly Vec3 WorldUp = new(0.0, 0.0, 1.0); // the sim's Z = up

    // The chase framing (B6's eye-grading, 2026-12-16): the first flight calls were "the jet is
    // barely visible" - at 250 m/s the old slot (100 m astern) plus the follow's steady-state
    // lag (speed / stiffness: ~83 m at 3/s) put the jet ~180 m out, and a 13.6 m wingspan read
    // as a ~4-degree dot - ~5% of the frame. The numbers below bring the effective gap to ~75 m
    // at cruise (the jet reads ~2.4x larger on screen). The lag rides on top of the slot at
    // speed, so the slot stays deliberately tight and the stiffness (6/s, time constant 1/6 s)
    // carries the smoothness.
    private const double BackOffBase = 20.0;      // m behind the jet at rest
    private const double BackOffPerSpeed = 0.055; // m of extra back-off per m/s (250 m/s -> ~34 m)
    private const double UpBase = 6.5;            // m above the jet at rest
    private const double UpPerSpeed = 0.016;      // m of extra height per m/s (250 m/s -> ~10.5 m)
    private const double LeadPerSpeed = 0.15;     // m of look-ahead per m/s (250 m/s -> ~37.5 m ahead)

    private Vec3 _position;
    private Vec3 _lookAt;

    /// <summary>The camera's world position (m).</summary>
    public Vec3 Position => _position;

    /// <summary>The point the camera looks at (m) - the jet's lead point.</summary>
    public Vec3 LookAt => _lookAt;

    /// <summary>
    /// Jumps the camera to its slot behind / above the jet (a battle launch, a view toggle:
    /// the first frame must not ease in from the origin). <paramref name="forward"/> is the
    /// jet's flight direction (unit-ish; a degenerate vector reads as north).
    /// </summary>
    public void Snap(Vec3 targetPos, Vec3 forward, double speedMs)
    {
        var f = SafeForward(forward);
        var speed = SafeSpeed(speedMs);
        _position = Desired(targetPos, f, speed);
        _lookAt = Lead(targetPos, f, speed);
    }

    /// <summary>
    /// Eases the camera toward its slot for the jet's current state and re-aims at the lead
    /// point. <paramref name="dt"/> is the frame's elapsed seconds (NaN / negative consumes
    /// nothing - a stalled window must not teleport the camera); the follow is frame-rate
    /// independent.
    /// </summary>
    public void Update(Vec3 targetPos, Vec3 forward, double speedMs, double dt)
    {
        if (double.IsNaN(dt) || dt <= 0.0)
        {
            dt = 0.0;
        }

        var f = SafeForward(forward);
        var speed = SafeSpeed(speedMs);
        var desired = Desired(targetPos, f, speed);
        var k = 1.0 - Math.Exp(-dt * Stiffness);
        _position = _position + (desired - _position) * k;
        _lookAt = Lead(targetPos, f, speed);
    }

    /// <summary>
    /// Lifts the camera to at least <paramref name="minZ"/> (the platform's ground-clearance
    /// clamp: terrain height + a margin). Never lowers it - the clamp only pushes up.
    /// </summary>
    public void ClampAbove(double minZ)
    {
        if (double.IsNaN(minZ) || _position.Z >= minZ)
        {
            return;
        }

        _position = new Vec3(_position.X, _position.Y, minZ);
    }

    /// <summary>
    /// The jet's flight-direction vector from its heading + pitch (radians; heading 0 = north,
    /// clockwise; pitch + = nose up). The single source for "where the nose points" - the
    /// camera's lead point, the 3D view's model orientation, and the shared <see
    /// cref="JetAttitude"/> basis all ride it. The formula matches <see
    /// cref="AirCombat.Core.Air.Aircraft.Velocity"/> (horizontal (sin h, cos h, 0) scaled by
    /// cos pitch, vertical sin pitch): X = east, Y = north, Z = up - level north flight points
    /// straight north (+Y). (W6 fixed the latent W4 bug: the Y and Z components were swapped,
    /// so level flight pointed the nose straight up.)
    /// </summary>
    public static Vec3 ForwardFrom(double headingRad, double pitchRad)
    {
        var cosPitch = Math.Cos(pitchRad);
        return new Vec3(Math.Sin(headingRad) * cosPitch, Math.Cos(headingRad) * cosPitch, Math.Sin(pitchRad));
    }

    // --- The slot geometry ---------------------------------------------------------------------

    private static Vec3 Desired(Vec3 target, Vec3 f, double speed) =>
        target - f * (BackOffBase + speed * BackOffPerSpeed) + WorldUp * (UpBase + speed * UpPerSpeed);

    private static Vec3 Lead(Vec3 target, Vec3 f, double speed) =>
        target + f * (speed * LeadPerSpeed);

    private static Vec3 SafeForward(Vec3 forward)
    {
        var f = forward.Normalized;
        return f.Length > 1e-9 ? f : Vec3.FromHeading(0.0); // degenerate: read as north, never NaN
    }

    private static double SafeSpeed(double speedMs) =>
        double.IsNaN(speedMs) || speedMs < 0.0 ? 0.0 : speedMs;
}

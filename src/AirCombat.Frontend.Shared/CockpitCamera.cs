using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The first-person cockpit camera's pose (W6): where the pilot's eye sits and which way it
/// looks, all in sim space. Rigidly attached to the airframe - the eye rides the jet's attitude
/// basis, so the view rolls with the jet (the horizon tilts through a turn, the canopy frame
/// swings): the difference from the chase camera, whose up axis is world up by design.
///
/// <para>The eye offset is the one shared constant: both frontends place the eye at the same
/// spot in the airframe (and draw their cockpit geometry around it), so the Windows MonoGame
/// interior and the iOS SceneKit interior (M5b) frame the picture identically. Head movement /
/// G-motion are a later refinement - the attachment stays rigid for now.</para>
/// </summary>
/// <param name="Position">The eye point in world space (m).</param>
/// <param name="Forward">The sight line - the jet's nose axis (unit).</param>
/// <param name="Up">The camera's up axis - the jet's canopy axis (unit; rolls with the jet).</param>
public readonly record struct CockpitPose(Vec3 Position, Vec3 Forward, Vec3 Up);

/// <summary>
/// The cockpit camera (W6 - the M5b analogue on Windows): a pure function of the jet's state -
/// no easing, no slot, no history (the chase camera's smooth-follow does not apply inside the
/// airframe). <see cref="JetAttitude.FromAngles"/> supplies the basis; the eye sits at
/// <see cref="EyeOffsetLocal"/> in the basis's local frame (x = right, y = canopy up, z = nose).
/// </summary>
public static class CockpitCamera
{
    /// <summary>
    /// The eye's offset in the jet's basis-local frame (m): on the canopy centerline (no right
    /// offset), 0.8 m above the fuselage centerline (just under the canopy apex), 3.0 m forward
    /// of the jet's origin (mid-cockpit, ahead of the wing root). Both frontends draw their
    /// cockpit geometry around this point.
    /// </summary>
    public static readonly Vec3 EyeOffsetLocal = new(0.0, 0.8, 3.0);

    /// <summary>
    /// The camera's pose for the jet's current state (heading / pitch / roll in radians; the
    /// same guards as <see cref="JetAttitude.FromAngles"/> - non-finite angles read as level
    /// north, never NaN).
    /// </summary>
    public static CockpitPose Pose(Vec3 jetPos, double headingRad, double pitchRad, double rollRad)
    {
        var basis = JetAttitude.FromAngles(headingRad, pitchRad, rollRad);
        var eye = EyeOffsetLocal;
        return new CockpitPose(
            jetPos + basis.Right * eye.X + basis.Up * eye.Y + basis.Forward * eye.Z,
            basis.Forward,
            basis.Up);
    }
}
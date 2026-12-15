using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// One honest contact in the 3D view's picture (W4 - phase 1 of the shared 3D-view concept):
/// a track from the player's own sensor / data-link picture (<see cref="Aircraft.Contacts"/>),
/// placed at its estimated world position - never a god-view track. The position is
/// sub-tick interpolated (the tick loop's <c>Alpha</c> between the last two ticks), so the
/// 3D view moves smoothly at the render rate while the sim stays at 10 Hz.
/// </summary>
/// <param name="TargetId">The tracked entity's id (the snapshot key + the deterministic order).</param>
/// <param name="Label">The track's name - the same callsign / <c>TRACK n</c> stand-in the HUD
/// uses (<see cref="HudModel.LabelFor"/>): the player reads one name per track, everywhere.</param>
/// <param name="Identification">The IFF identification the contact carries (the renderer's
/// color choice: hostile / friendly / unknown / neutral).</param>
/// <param name="IsCoasted">Whether the track is coasted (predicted while masked).</param>
/// <param name="Pos">The interpolated world position (m).</param>
/// <param name="Vel">The sensor's estimated velocity (m/s) - the track's current best guess.</param>
/// <param name="IsSelected">Whether this is the player's currently selected target.</param>
public readonly record struct ViewContactFrame(
    int TargetId,
    string Label,
    Identification Identification,
    bool IsCoasted,
    Vec3 Pos,
    Vec3 Vel,
    bool IsSelected);

/// <summary>
/// The 3D view's frame (W4): everything the external chase view draws, assembled from the
/// player's own picture - the jet's interpolated state + flight direction, and the honest
/// contact tracks. <see cref="ViewFrameBuilder"/> assembles it (a pure observer, the
/// HudModel pattern); the platform renderers draw it - Windows W4 (MonoGame) today, iOS M5a
/// (SceneKit) later. The frame leaks nothing the cockpit does not already show.
///
/// <para>Units are world units (meters, radians); the frame is a render-time snapshot - the
/// battle may tick several times between renders.</para>
/// </summary>
/// <param name="PlayerPos">The player jet's interpolated world position (m).</param>
/// <param name="PlayerForward">The jet's flight-direction vector (heading + pitch; the camera's
/// lead axis and the models' orientation both ride it).</param>
/// <param name="HeadingRad">The jet's heading [0, 2pi) (0 = north, clockwise).</param>
/// <param name="PitchRad">The jet's pitch (+ = nose up).</param>
/// <param name="RollRad">The jet's roll attitude (-pi, pi]; + = right wing down.</param>
/// <param name="SpeedMs">The jet's true airspeed (m/s).</param>
/// <param name="Contacts">The honest contact picture (ascending target id - the deterministic order).</param>
public sealed record ViewFrame(
    Vec3 PlayerPos,
    Vec3 PlayerForward,
    double HeadingRad,
    double PitchRad,
    double RollRad,
    double SpeedMs,
    IReadOnlyList<ViewContactFrame> Contacts);

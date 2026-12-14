using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The gamepad's haptics bridge (W2 mechanism, W3 mapping): drives the connected controller's
/// motors from the canonical <see cref="CockpitCues"/> frame. The event->cue mapping lives in the
/// shared <see cref="CockpitCueMapper"/> (W3) so audio and haptics stay in lockstep; this class is
/// only the platform playback bridge (MonoGame's <c>GamePad.SetVibration</c>).
/// </summary>
internal sealed class VibrationController
{
    private readonly GamepadInput _gamepad;

    public VibrationController(GamepadInput gamepad) => _gamepad = gamepad;

    /// <summary>Applies a cue frame to the controller motors.</summary>
    public void Apply(CockpitCues cues) => _gamepad.SetVibration(cues.LeftMotor, cues.RightMotor);

    /// <summary>Silences the motors (the menu, a pause, and the battle-over screen stop the rumble).</summary>
    public void Stop() => _gamepad.SetVibration(0.0, 0.0);
}

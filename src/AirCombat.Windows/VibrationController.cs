using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The gamepad's haptics bridge (W2): drives the connected controller's motors from the battle's
/// live state, mirroring the iOS haptics plan — gun rumble while the trigger is held, a missile-launch
/// transient, a directional MAW buzz (left / right motor by the inbound missile's bearing), and a
/// kill / crash confirmation pulse.
///
/// <para><b>Provisional by design.</b> The event→cue mapping that decides <i>which</i> cue fires on
/// <i>which</i> event is W3's canonical shared work (<c>frontend-shared-core.md</c> lists it under the
/// W3 backlog). W2 lands the <i>mechanism</i> and a first-cut mapping so the cockpit has feel now; W3
/// lifts the mapping into the shared library (where audio cues live too) and this class becomes a thin
/// playback bridge. The cue sources are all honest observers: the mapper's command edges (the player's
/// own launches), the HUD frame's MAW warnings (the jet's own EW estimate), and the sim's event log.</para>
/// </summary>
internal sealed class VibrationController
{
    // Provisional cue levels (tunable; W3 owns the canonical mapping). Intensities are 0..1 motor drive.
    private const double GunRumble = 0.30;
    private const double LaunchIntensity = 0.70;
    private const double LaunchSeconds = 0.25;
    private const double ConfirmIntensity = 0.50;
    private const double ConfirmSeconds = 0.18;
    private const double MawIntensity = 0.40;
    private const double MawDeadBandDeg = 15.0; // within ±15° of the nose: both motors, half strength

    private readonly GamepadInput _gamepad;
    private double _launchRemaining;
    private double _confirmRemaining;
    private int _eventCursor;

    public VibrationController(GamepadInput gamepad) => _gamepad = gamepad;

    /// <summary>Clears the transients + the event cursor (a new battle starts silent).</summary>
    public void Reset()
    {
        _launchRemaining = 0.0;
        _confirmRemaining = 0.0;
        _eventCursor = 0;
    }

    /// <summary>Silences the motors (the menu, a pause, and the battle-over screen stop the rumble).</summary>
    public void Stop() => _gamepad.SetVibration(0.0, 0.0);

    /// <summary>
    /// Advances the transients by <paramref name="dtSeconds"/> and sets the motors from the live cues:
    /// the held gun, the player's launch command edges, new kill / crash events, and the MAW's inbound
    /// bearing. Call once per frame after the tick loop (so the newest events are folded in).
    /// </summary>
    public void Update(
        double dtSeconds,
        bool gunHeld,
        IReadOnlyList<ManualCommandKind> commandEdges,
        HudFrame? frame,
        BattleSimulation sim)
    {
        _launchRemaining = Math.Max(0.0, _launchRemaining - dtSeconds);
        _confirmRemaining = Math.Max(0.0, _confirmRemaining - dtSeconds);

        // The player's own missile launch: (re)start the transient.
        foreach (var command in commandEdges)
        {
            if (command is ManualCommandKind.LaunchIr or ManualCommandKind.LaunchSarh or ManualCommandKind.LaunchArh)
            {
                _launchRemaining = LaunchSeconds;
                break;
            }
        }

        // Kill / crash confirmation: fold in the sim events appended since the last frame.
        while (_eventCursor < sim.Events.Count)
        {
            var e = sim.Events[_eventCursor++];
            if (e.Type is SimEventType.Kill or SimEventType.Crash)
            {
                _confirmRemaining = ConfirmSeconds;
            }
        }

        var gun = gunHeld ? GunRumble : 0.0;
        var launch = _launchRemaining > 0.0 ? LaunchIntensity : 0.0;
        var confirm = _confirmRemaining > 0.0 ? ConfirmIntensity : 0.0;

        // MAW: the inbound missile's bearing picks the motor (left / right of the nose).
        var mawLeft = 0.0;
        var mawRight = 0.0;
        if (frame is { } f && f.Warnings.InboundMissile && f.Warnings.InboundBearingDeg is { } bearing)
        {
            if (bearing < -MawDeadBandDeg)
            {
                mawLeft = MawIntensity;
            }
            else if (bearing > MawDeadBandDeg)
            {
                mawRight = MawIntensity;
            }
            else
            {
                mawLeft = MawIntensity * 0.5;
                mawRight = MawIntensity * 0.5;
            }
        }

        // Sum the cues and clamp (a launch spike rides on top of the gun / MAW rumble).
        _gamepad.SetVibration(
            Math.Clamp(gun + launch + confirm + mawLeft, 0.0, 1.0),
            Math.Clamp(gun + launch + confirm + mawRight, 0.0, 1.0));
    }
}
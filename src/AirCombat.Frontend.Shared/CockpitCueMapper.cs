using AirCombat.Core;
using AirCombat.Core.AI;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The canonical event->cue mapping (W3  -  <c>frontend-shared-core.md</c>): turns one frame of
/// battle state into a <see cref="CockpitCues"/> frame the platform bridges play (haptics motors,
/// audio mixer). This is the single source of truth both front-ends share  -  W2's vibration
/// controller used to carry a provisional copy of this mapping; W3 lifts it here so audio and
/// haptics drive off the same cues and the mapping is CI-tested once.
///
/// <para>The mapper is stateful in one narrow way: it keeps the event-log cursor and the
/// transient timers (a launch spike, a hit/kill confirmation) so a cue that fires on an event
/// edge lingers for its cue duration across frames. <see cref="Reset"/> clears that state for a
/// new battle. It never touches the sim.</para>
/// </summary>
public sealed class CockpitCueMapper
{
    // --- Haptic levels (0..1 motor drive)  -  the canonical mapping. -----------------------------
    /// <summary>Gun rumble level while the trigger is held.</summary>
    public const double GunRumble = 0.30;

    /// <summary>Missile-launch transient peak (both motors).</summary>
    public const double LaunchIntensity = 0.70;

    /// <summary>How long the launch transient lasts (seconds).</summary>
    public const double LaunchSeconds = 0.25;

    /// <summary>Kill/crash confirmation transient peak.</summary>
    public const double KillConfirmIntensity = 0.50;

    /// <summary>How long the kill/crash confirmation lasts (seconds).</summary>
    public const double KillConfirmSeconds = 0.18;

    /// <summary>Hit confirmation transient peak (a hit, short of a kill).</summary>
    public const double HitConfirmIntensity = 0.35;

    /// <summary>How long the hit confirmation lasts (seconds).</summary>
    public const double HitConfirmSeconds = 0.12;

    /// <summary>MAW directional buzz level (the motor on the threat's side).</summary>
    public const double MawIntensity = 0.40;

    /// <summary>Within +/-this bearing (deg) of the nose the MAW buzzes both motors at half strength.</summary>
    public const double MawDeadBandDeg = 15.0;

    /// <summary>Representative fast-jet top speed (m/s) used to normalize the wind/airspeed layer.</summary>
    public const double ReferenceTopSpeedMs = 700.0;

    /// <summary>How long the radio-chatter blip lasts (seconds).</summary>
    public const double RadioBlipSeconds = 0.10;

    /// <summary>Radio blip level.</summary>
    public const double RadioBlipIntensity = 0.12;

    private double _launchRemaining;
    private double _hitRemaining;
    private double _killRemaining;
    private double _radioRemaining;
    private int _eventCursor;

    /// <summary>Clears the transients + the event cursor (a new battle starts silent).</summary>
    public void Reset()
    {
        _launchRemaining = 0.0;
        _hitRemaining = 0.0;
        _killRemaining = 0.0;
        _radioRemaining = 0.0;
        _eventCursor = 0;
    }

    /// <summary>
    /// Builds the cue frame for this render frame. Advances the transient timers by
    /// <paramref name="dtSeconds"/>, folds in any sim events appended since the last call, and
    /// combines the sustained cues (gun, MAW, engine/wind) with the transients. The
    /// <paramref name="commandEdges"/> are the player's own command edges this frame (the mapper's
    /// <see cref="InputMapper.CommandEdges"/>  -  a launch edge is the player's own missile shot).
    /// </summary>
    public CockpitCues Update(
        double dtSeconds,
        bool gunHeld,
        IReadOnlyList<ManualCommandKind> commandEdges,
        HudFrame? frame,
        IReadOnlyList<SimEvent> events)
    {
        ArgumentNullException.ThrowIfNull(commandEdges);
        ArgumentNullException.ThrowIfNull(events);

        if (double.IsNaN(dtSeconds) || dtSeconds < 0.0)
        {
            dtSeconds = 0.0;
        }

        _launchRemaining = Math.Max(0.0, _launchRemaining - dtSeconds);
        _hitRemaining = Math.Max(0.0, _hitRemaining - dtSeconds);
        _killRemaining = Math.Max(0.0, _killRemaining - dtSeconds);
        _radioRemaining = Math.Max(0.0, _radioRemaining - dtSeconds);

        // The player's own missile launch: (re)start the transient.
        foreach (var command in commandEdges)
        {
            if (command is ManualCommandKind.LaunchIr or ManualCommandKind.LaunchSarh or ManualCommandKind.LaunchArh)
            {
                _launchRemaining = LaunchSeconds;
                break;
            }
        }

        // Fold in the sim events appended since the last frame. A kill/crash dominates a hit.
        while (_eventCursor < events.Count)
        {
            var e = events[_eventCursor++];
            if (e.Type is SimEventType.Kill or SimEventType.Crash)
            {
                _killRemaining = KillConfirmSeconds;
            }
            else if (e.Type == SimEventType.Hit)
            {
                _hitRemaining = HitConfirmSeconds;
            }
            else if (e.Type == SimEventType.Radio)
            {
                _radioRemaining = RadioBlipSeconds;
            }
        }

        var gun = gunHeld ? GunRumble : 0.0;
        var launch = _launchRemaining > 0.0 ? LaunchIntensity : 0.0;
        var kill = _killRemaining > 0.0 ? KillConfirmIntensity : 0.0;
        var hit = _killRemaining > 0.0 ? 0.0 : (_hitRemaining > 0.0 ? HitConfirmIntensity : 0.0);

        // MAW: the inbound missile's bearing picks the motor (left / right of the nose).
        var mawLeft = 0.0;
        var mawRight = 0.0;
        var inbound = frame is { } f && f.Warnings.InboundMissile;
        double? bearing = inbound ? frame!.Warnings.InboundBearingDeg : null;
        if (inbound && bearing is { } b)
        {
            if (b < -MawDeadBandDeg)
            {
                mawLeft = MawIntensity;
            }
            else if (b > MawDeadBandDeg)
            {
                mawRight = MawIntensity;
            }
            else
            {
                mawLeft = MawIntensity * 0.5;
                mawRight = MawIntensity * 0.5;
            }
        }
        else if (inbound)
        {
            // Inbound but no bearing resolved: buzz both sides gently rather than nothing.
            mawLeft = MawIntensity * 0.5;
            mawRight = MawIntensity * 0.5;
        }

        var left = Math.Clamp(gun + launch + kill + hit + mawLeft, 0.0, 1.0);
        var right = Math.Clamp(gun + launch + kill + hit + mawRight, 0.0, 1.0);

        var rwr = frame?.Warnings.Rwr ?? false;
        var throttle = Math.Clamp(frame?.Throttle ?? 0.0, 0.0, 1.0);
        var speedFrac = Math.Clamp((frame?.SpeedMs ?? 0.0) / ReferenceTopSpeedMs, 0.0, 1.0);
        var afterburner = frame?.Afterburner ?? false;

        return new CockpitCues(
            left,
            right,
            gunHeld,
            _launchRemaining > 0.0,
            _killRemaining > 0.0,
            _hitRemaining > 0.0 && _killRemaining <= 0.0,
            _radioRemaining > 0.0,
            rwr,
            inbound,
            bearing,
            throttle,
            speedFrac,
            afterburner);
    }
}

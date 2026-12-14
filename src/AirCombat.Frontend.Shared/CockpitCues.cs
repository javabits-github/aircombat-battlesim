using AirCombat.Core;
using AirCombat.Core.AI;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The cockpit's per-frame cue frame (W3  -  the canonical event->cue mapping,
/// <c>frontend-shared-core.md</c>): the haptic motor drive and the audio cue state that a
/// frame of battle produces. <see cref="CockpitCueMapper"/> is the single source of truth for
/// which battle condition becomes which cue; the platform bridges (a gamepad's vibration motors,
/// an audio mixer) consume this frame and nothing else, so audio and haptics stay in lockstep
/// and the mapping is unit-tested once in the shared library.
///
/// <para>Every field is an honest observer of the player's own picture: the player's command
/// edges (own launches), the held trigger (own gun), the HUD frame's EW warnings (own RWR/MAW
/// estimate), and the sim's event log. No god-view state reaches a cue.</para>
/// </summary>
/// <param name="LeftMotor">Left gamepad motor drive, 0..1 (gun/launch/confirm rumble + MAW left-of-nose).</param>
/// <param name="RightMotor">Right gamepad motor drive, 0..1 (gun/launch/confirm rumble + MAW right-of-nose).</param>
/// <param name="GunFiring">The gun trigger is held this frame (a sustained cue  -  the gun's fire rate meters the shots).</param>
/// <param name="Launch">A missile-launch transient fired this frame (the player's own Fox 1/2/3 edge).</param>
/// <param name="KillConfirm">A kill/crash confirmation transient is active this frame.</param>
/// <param name="HitConfirm">A weapon-hit confirmation transient is active this frame (a hit the log just reported).</param>
/// <param name="RadioBlip">A radio-chatter blip fired this frame (a radio call landed in the ticker).</param>
/// <param name="RwrAlert">The RWR is alerting (a radar paints the jet)  -  a sustained warning bed.</param>
/// <param name="InboundMissile">A missile is inbound on the MAW  -  a sustained warning.</param>
/// <param name="InboundBearingDeg">The MAW bearing from the nose when <paramref name="InboundMissile"/> is true (null otherwise).</param>
/// <param name="EngineThrottle">The engine power setting 0..1 (drives the engine layer's pitch/level).</param>
/// <param name="AirspeedFraction">Airspeed as a fraction of a representative fast-jet top speed, 0..1 (drives the wind layer).</param>
/// <param name="Afterburner">The afterburner is lit (brightens the engine layer).</param>
public readonly record struct CockpitCues(
    double LeftMotor,
    double RightMotor,
    bool GunFiring,
    bool Launch,
    bool KillConfirm,
    bool HitConfirm,
    bool RadioBlip,
    bool RwrAlert,
    bool InboundMissile,
    double? InboundBearingDeg,
    double EngineThrottle,
    double AirspeedFraction,
    bool Afterburner);

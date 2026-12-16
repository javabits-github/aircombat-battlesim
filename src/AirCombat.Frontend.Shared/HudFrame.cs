using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// One honest contact on the HUD's radar picture - a track from the player's own sensor /
/// data-link picture (<see cref="Aircraft.Contacts"/>), never a god-view track. The scope
/// position is normalized (the scope's radius = 1.0, heading-up: the player's nose is up).
/// </summary>
/// <param name="TargetId">The tracked entity's id (the selection key).</param>
/// <param name="Label">What the HUD calls the track: the target's callsign when the jet
/// knows it, else <c>TRACK n</c> (the honest stand-in for an unnamed contact).</param>
/// <param name="Identification">The IFF identification the contact carries (I3) - the
/// renderer's symbol choice (hostile / friendly / unknown / neutral).</param>
/// <param name="IsCoasted">Whether the track is coasted (predicted while masked) - the
/// renderer draws it less certainly than a fresh fix.</param>
/// <param name="RangeM">The range to the estimated position (m).</param>
/// <param name="RelativeBearingDeg">The bearing from the player's nose (0 = ahead, + = right).</param>
/// <param name="ElevationDeg">The elevation from the player (+ = above) - the gunsight pip's axis.</param>
/// <param name="Scope">The normalized heading-up scope position.</param>
/// <param name="IsSelected">Whether this is the player's currently selected target.</param>
public readonly record struct HudContactFrame(
    int TargetId,
    string Label,
    Identification Identification,
    bool IsCoasted,
    double RangeM,
    double RelativeBearingDeg,
    double ElevationDeg,
    HudContactProjection Scope,
    bool IsSelected);

/// <summary>
/// The heading-up scope position of a contact, in normalized units (the scope's radius = 1.0;
/// screen convention x = right, y = down, the player's nose up). <see cref="Out"/> marks a
/// contact beyond the current scope range - the renderer clamps it to the rim and marks it.
/// </summary>
/// <param name="X">The normalized x (right +).</param>
/// <param name="Y">The normalized y (down +; dead ahead is negative).</param>
/// <param name="NormalizedRange">The true range / scope range (may exceed 1).</param>
/// <param name="Out">Whether the contact is beyond the scope range.</param>
public readonly record struct HudContactProjection(double X, double Y, double NormalizedRange, bool Out);

/// <summary>
/// One carried weapon store on the HUD's stores panel: the missile type's name, the rounds
/// left, and its Fox number (the sim's convention: 1 = IR, 2 = SARH, 3 = ARH - 0 for a
/// store that is not an air-to-air missile).
/// </summary>
/// <param name="Name">The missile type's name.</param>
/// <param name="Count">The rounds left.</param>
/// <param name="FoxNumber">The Fox number (0 = none).</param>
public readonly record struct HudStoreFrame(string Name, int Count, int FoxNumber);

/// <summary>
/// One line of the HUD's event ticker: a battle event (<see cref="SimEvent"/>) in display
/// form. The ticker shows the battle's most recent events - the same feed the audio / haptics
/// cues trigger off (the event->cue contract), so what the player reads and what they hear
/// stay in step.
/// </summary>
/// <param name="Time">The battle time (s) the event fired at.</param>
/// <param name="Type">The event kind.</param>
/// <param name="Message">The event message (byte-identical to the sim's - the log / TacView string).</param>
public readonly record struct HudEventLine(double Time, SimEventType Type, string Message);

/// <summary>
/// The HUD's warning lamps (the RWR + MAW warnings, canonical HUD v1 list): the radar warning
/// receiver's alert state, the ground-radar (SAM) alert, an inbound missile on the MAW, and -
/// when there is one - the MAW's bearing to it (degrees from the player's nose, so the
/// renderer can point the warning the right way). All read off the player's own EW suite.
/// </summary>
/// <param name="Rwr">The RWR is alerting (a radar is painting the jet).</param>
/// <param name="GroundRwr">The ground-radar (SAM) warning is alerting.</param>
/// <param name="InboundMissile">A missile is inbound on the MAW.</param>
/// <param name="InboundBearingDeg">The MAW estimate's bearing from the nose (null when no missile).</param>
public readonly record struct HudWarnings(bool Rwr, bool GroundRwr, bool InboundMissile, double? InboundBearingDeg);

/// <summary>
/// The complete HUD v1 frame (<c>frontend-shared-core.md</c> section HUD v1 spec - the canonical
/// list both frontends render): artificial horizon + heading / speed / altitude tapes, the
/// radar scope (honest contacts only), the gunsight, the weapon / fuel state, the RWR + MAW
/// warnings, and the event ticker. <see cref="HudModel.Build"/> assembles it from the battle
/// (a pure observer); the renderers draw it - the math and the data live here so both
/// frontends' HUDs stay identical.
///
/// <para>Units are the sim's own SI display units: degrees, m/s, m, fractions — the
/// cockpit converts to feet/knots at draw time (<see cref="HudUnits"/>, the US/NATO
/// convention), the way a PFD converts from the bus. The frame is a snapshot - the
/// battle may tick several times between renders; the renderer draws the latest.</para>
/// </summary>
/// <param name="HeadingDeg">The jet's heading [0, 360).</param>
/// <param name="PitchDeg">The pitch angle (+ = nose up).</param>
/// <param name="RollDeg">The roll attitude (-180, 180]; + = right wing down.</param>
/// <param name="SpeedMs">The true airspeed (m/s).</param>
/// <param name="AltitudeM">The altitude above mean sea level (m).</param>
/// <param name="VerticalSpeedMs">The climb rate (m/s, + = up).</param>
/// <param name="Throttle">The power setting 0..1.</param>
/// <param name="Afterburner">Afterburner engaged.</param>
/// <param name="FuelFraction">The fuel remaining as a fraction of capacity, 0..1.</param>
/// <param name="Integrity">The airframe's structural integrity, 0..1.</param>
/// <param name="Callsign">The player jet's radio callsign.</param>
/// <param name="Airframe">The player jet's airframe name.</param>
/// <param name="IsManual">Whether the jet is under player control (the M1 seam) - the HUD's MANUAL / AI state.</param>
/// <param name="SelectedTargetId">The player's selected target (null = nothing selected).</param>
/// <param name="ScopeRangeM">The radar's current auto-range (m).</param>
/// <param name="Contacts">The honest contact picture (ascending target id - the deterministic order).</param>
/// <param name="GunAmmo">The gun's rounds left.</param>
/// <param name="Flares">The flares left.</param>
/// <param name="Chaff">The chaff left.</param>
/// <param name="Stores">The carried missile types with rounds left.</param>
/// <param name="Warnings">The RWR / MAW warning lamps.</param>
/// <param name="Ticker">The battle's most recent events (ascending time - the renderer shows the newest).</param>
/// <param name="BattleTime">The battle clock (s).</param>
/// <param name="BattleResult">The battle's decisive outcome (null while it runs).</param>
/// <param name="Seed">The battle's seed (the session's identity - the status line shows it so
/// the player can note the battle for reproduction; inert metadata, as in Core).</param>
public sealed record HudFrame(
    double HeadingDeg,
    double PitchDeg,
    double RollDeg,
    double SpeedMs,
    double AltitudeM,
    double VerticalSpeedMs,
    double Throttle,
    bool Afterburner,
    double FuelFraction,
    double Integrity,
    string Callsign,
    string Airframe,
    bool IsManual,
    int? SelectedTargetId,
    double ScopeRangeM,
    IReadOnlyList<HudContactFrame> Contacts,
    int GunAmmo,
    int Flares,
    int Chaff,
    IReadOnlyList<HudStoreFrame> Stores,
    HudWarnings Warnings,
    IReadOnlyList<HudEventLine> Ticker,
    double BattleTime,
    string? BattleResult,
    int Seed);

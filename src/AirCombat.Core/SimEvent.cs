namespace AirCombat.Core;

/// <summary>
/// The kind of a battle event. Events are appended to <see cref="BattleSimulation.Events"/>
/// as the battle unfolds and drive the terminal log, the TacView exporter, and the tests.
/// </summary>
public enum SimEventType
{
    /// <summary>General information (e.g. a battle starting or ending).</summary>
    Info,
    /// <summary>A squadron was given a new order.</summary>
    Order,
    /// <summary>A missile was launched.</summary>
    Launch,
    /// <summary>A weapon scored a hit.</summary>
    Hit,
    /// <summary>A weapon missed its target.</summary>
    Miss,
    /// <summary>A countermeasure decoyed an inbound missile.</summary>
    Decoy,
    /// <summary>An aircraft was shot down.</summary>
    Kill,
    /// <summary>An aircraft crashed (e.g. into terrain).</summary>
    Crash,
    /// <summary>An aircraft landed at its base (returned to base, retired safely).</summary>
    Landed,
    /// <summary>An aircraft ran out of fuel.</summary>
    Fuel,
    /// <summary>A squadron was wiped out.</summary>
    Wipeout,
    /// <summary>A pilot radio call over the tactical net (e.g. "bandit bandit").</summary>
    Radio,
    /// <summary>A pilot began a combat flight maneuver (e.g. a break, scissors, yo-yo).</summary>
    Maneuver,
    /// <summary>
    /// An aircraft's subsystem was lost to damage (I1) - the message names the
    /// subsystem (engine / radar / flight controls / pilot). Raised once, on the
    /// crossing: a wounded subsystem does not re-raise, and a lost one's mission
    /// effect (glide/eject, dark radar, crash) follows.
    /// </summary>
    Damage,
    /// <summary>
    /// A pilot ejected (I1 - engine failure the jet cannot glide home from): the jet
    /// is lost (<see cref="BattleSimulation.FlyingCount"/> drops it) but the pilot
    /// bailed out - a mission kill, not a shoot-down.
    /// </summary>
    Ejected,
    /// <summary>
    /// A ship was sunk (I2): its integrity crossed zero under weapon fire - the
    /// message names the ship and its killer. The ship is removed from the battle's
    /// living picture (<see cref="BattleSimulation.Ships"/> keeps the wreck for the
    /// record, <see cref="Ship.Alive"/> is false).
    /// </summary>
    Sunk,
    /// <summary>
    /// A weapon was released at a contact that is not a confirmed hostile (I3) - an unknown
    /// or civilian identification engaged under a weapons-free ROE. The squadron's doctrine
    /// permits the shot, but the event logs the engagement: the audit trail for ROE discipline
    /// (and the terminal log's record of a non-hostile engagement).
    /// </summary>
    RoeViolation,
    /// <summary>
    /// A weapon hit an aircraft of the same coalition (I3) - blue-on-blue / fratricide, the
    /// consequence of engaging an unknown or civilian contact under a weapons-free ROE. The
    /// message names the victim and the weapon that hit it.
    /// </summary>
    Fratricide,
}

/// <summary>A timestamped battle event, used for the log and for tests.</summary>
public readonly record struct SimEvent(double Time, SimEventType Type, string Message);

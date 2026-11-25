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
}

/// <summary>A timestamped battle event, used for the log and for tests.</summary>
public readonly record struct SimEvent(double Time, SimEventType Type, string Message);

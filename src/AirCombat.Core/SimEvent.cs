namespace AirCombat.Core;

public enum SimEventType
{
    Info,
    Order,
    Launch,
    Hit,
    Miss,
    Decoy,
    Kill,
    Crash,
    Fuel,
    Wipeout,
}

/// <summary>A timestamped battle event, used for the log and for tests.</summary>
public readonly record struct SimEvent(double Time, SimEventType Type, string Message);

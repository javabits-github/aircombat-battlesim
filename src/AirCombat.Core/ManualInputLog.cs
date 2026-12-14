using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;

namespace AirCombat.Core;

/// <summary>
/// One tick of the player-input log (M1 - the manual-flight seam, <c>frontend-shared-core</c>
/// section M1): every player-intent channel the tick carried - the manual flight values of the
/// player's jets, the weapon / countermeasure / selection commands queued for them, and any
/// squadron orders issued. The battle records this log as it runs
/// (<see cref="BattleSimulation.InputLog"/>); a replay file (format 2) captures it, and a
/// replay re-applies it tick for tick (<see cref="BattleSimulation.ApplyInputs"/>), so a
/// battle with a player jet is fully replayable from scenario + seed + the log - the
/// "inputs are recorded from day one" discipline the front-end plans build on (the same log
/// feeds the ghost / replay / async-multiplayer backlog).
///
/// <para>The log is sparse: a tick with no player intent (an AI-driven battle, or a manual
/// session's quiet moments) carries no entry. Entries are kept in ascending tick order;
/// <see cref="Tick"/> is the 1-based index of the tick the entry's inputs apply to - the
/// tick boundary the session issued them at.</para>
/// </summary>
public sealed class InputLogEntry
{
    /// <summary>The 1-based tick index these inputs apply to (the tick they are re-applied before).</summary>
    public required int Tick { get; init; }

    /// <summary>The manual-flight snapshot per player jet (a release - the jet handed back to
    /// the AI - is an explicit record with <see cref="ManualFlightRecord.Manual"/> false).</summary>
    public List<ManualFlightRecord> Flight { get; set; } = new();

    /// <summary>The weapon / countermeasure / selection commands queued for the tick, in queue order.</summary>
    public List<ManualCommandRecord> Commands { get; set; } = new();

    /// <summary>The squadron orders issued for the tick (the wingman-orders channel).</summary>
    public List<OrderInputRecord> Orders { get; set; } = new();
}

/// <summary>
/// One jet's flight commands for one tick (an input-log record). <see cref="Manual"/> true:
/// the jet is under manual control and the values are the player's commands (the same
/// conventions as <see cref="ManualInput"/>). <see cref="Manual"/> false: an explicit
/// release - the jet left manual control this tick (released, destroyed, or landed), and the
/// replay hands it back to the AI.
/// </summary>
public sealed record ManualFlightRecord
{
    /// <summary>The aircraft id the commands belong to.</summary>
    public required int Aircraft { get; init; }

    /// <summary>Whether the jet is under manual control this tick (false = a release record).</summary>
    public required bool Manual { get; init; }

    /// <summary>Desired yaw rate (rad/s, + = right).</summary>
    public double Turn { get; init; }

    /// <summary>Desired climb rate (m/s, + = up).</summary>
    public double Climb { get; init; }

    /// <summary>Desired roll rate (rad/s, + = right wing down).</summary>
    public double Roll { get; init; }

    /// <summary>Power setting 0..1.</summary>
    public double Throttle { get; init; }

    /// <summary>Afterburner on/off.</summary>
    public bool Afterburner { get; init; }
}

/// <summary>One queued player command for one jet (an input-log record) - the intent; the
/// target resolves at execution against the jet's honest contact picture (the same state in
/// the replay, so the same resolution).</summary>
public sealed record ManualCommandRecord
{
    /// <summary>The aircraft id the command belongs to (a manual jet).</summary>
    public required int Aircraft { get; init; }

    /// <summary>The command (gun / Fox 1-3 / cycle / countermeasures).</summary>
    public required ManualCommandKind Kind { get; init; }
}

/// <summary>
/// One squadron order issued by the player (an input-log record) - the wingman-orders
/// channel. The squadron is named by name + faction (the campaign record's key convention);
/// the Move point rides as a plain [x, y, z] triple.
/// </summary>
public sealed record OrderInputRecord
{
    /// <summary>The squadron's name.</summary>
    public required string Squadron { get; init; }

    /// <summary>The squadron's faction (with the name, the identity a replay resolves).</summary>
    public required Faction Faction { get; init; }

    /// <summary>The order kind.</summary>
    public required OrderKind Kind { get; init; }

    /// <summary>The target aircraft id (an Engage order), or null.</summary>
    public int? TargetId { get; init; }

    /// <summary>The escorted aircraft id (an Escort order), or null.</summary>
    public int? EscortId { get; init; }

    /// <summary>The destination point [x, y, z] (a Move order), or null.</summary>
    public double[]? Point { get; init; }
}
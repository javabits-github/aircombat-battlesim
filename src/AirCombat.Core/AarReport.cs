using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core;

/// <summary>
/// One resolved kill in a battle (K4): a kill-outcome <see cref="Shot"/> with its
/// participants resolved to names — the structured kill timeline the after-action report
/// presents (the event stream's Kill messages are display strings; the shot records are
/// the honest attribution, the same source the validation harness measures from).
/// </summary>
public sealed record AarKill
{
    /// <summary>The battle time (s) at which the shot resolved.</summary>
    public required double Time { get; init; }

    /// <summary>The weapon: the missile type's name (e.g. "AIM-120D") or "gun" for a cannon round.</summary>
    public required string Weapon { get; init; }

    /// <summary>The shooter's entity id.</summary>
    public required int LauncherId { get; init; }

    /// <summary>The shooter's name — the aircraft's callsign, or the ground unit's / ship's
    /// name; <c>#id</c> when the entity cannot be resolved (defensive — dead aircraft stay
    /// in the lists, so resolution normally succeeds).</summary>
    public required string Launcher { get; init; }

    /// <summary>The shooter's faction.</summary>
    public required Faction LauncherFaction { get; init; }

    /// <summary>The victim's entity id (a kill shot always has one; null is carried
    /// defensively — the tally skips it).</summary>
    public required int? TargetId { get; init; }

    /// <summary>The victim's name (the aircraft's callsign, or the ground unit's / ship's
    /// name; <c>#id</c> when unresolvable), or null when the shot carried no target id.</summary>
    public required string? Target { get; init; }

    /// <summary>The victim's faction, or null when the shot carried no target.</summary>
    public required Faction? TargetFaction { get; init; }

    /// <summary>Whether a countermeasure decoyed the shot (the kill still resolved — the
    /// flag keeps the decoy visible in the report, mirroring <see cref="Shot.Decoyed"/>).</summary>
    public required bool Decoyed { get; init; }
}

/// <summary>
/// The after-action report (K4): a structured review of one battle — the headline
/// result, the loss tally, the per-weapon performance, the resolved kill timeline, and
/// the event stream as recorded. <b>A pure observer</b>: it reads the sim's state and the
/// diagnostic records (<see cref="BattleSimulation.ShotRecords"/>,
/// <see cref="BattleSimulation.Events"/>) and never mutates, never touches the RNG, and
/// cannot affect the battle — the same contract as <see cref="Shot"/> and
/// <see cref="BattleFingerprint"/>. Build it any time (mid-battle it reviews the partial
/// picture; at <c>BattleOver</c> it is the full report).
///
/// <para>The stats layer <b>reuses the validation harness's own measurement</b>
/// (<see cref="EngagementOutcome.FromSimulation"/>): kills / crashes / landed / ground /
/// ships tallied from the shot records (not parsed from the display-only event messages —
/// bullet hits raise no events, so the event stream cannot see gun Pk), per-weapon Pk and
/// gate agreement, the exchange ratio. What the AAR adds on top is the player-facing
/// layer: the participants resolved to names (<see cref="AarKill"/>), the event timeline
/// (the radio calls, maneuvers, and ROE discipline the strings carry), and the result
/// headline. It is view-only — no file format (the ACMI export carries the raw record for
/// sharing and watching).</para>
/// </summary>
public sealed class AarReport
{
    /// <summary>The battle's label (the scenario / engagement name the caller supplies).</summary>
    public required string Label { get; init; }

    /// <summary>The battle's RNG seed (read off the sim — battle metadata, inert).</summary>
    public required int Seed { get; init; }

    /// <summary>The battle time (s) at which the report was built.</summary>
    public required double Duration { get; init; }

    /// <summary>Whether the battle had reached a decisive outcome when the report was built.</summary>
    public required bool BattleOver { get; init; }

    /// <summary>The sim's own result string (e.g. "Blue wins"), or null mid-battle.</summary>
    public required string? Result { get; init; }

    /// <summary>The outcome measurement — the validation harness's tally, reused: kills /
    /// crashes / landed per faction, ground kills, ship sinks, per-weapon performance,
    /// the exchange ratio, the first kill's time.</summary>
    public required EngagementOutcome Outcome { get; init; }

    /// <summary>The resolved kill timeline — every kill-outcome shot with its participants
    /// by name, in resolution order.</summary>
    public required IReadOnlyList<AarKill> Kills { get; init; }

    /// <summary>The event stream as recorded — a point-in-time snapshot of
    /// <see cref="BattleSimulation.Events"/> (the log the terminal renders and the TacView
    /// exporter feeds; the message strings are the contract, never parsed).</summary>
    public required IReadOnlyList<SimEvent> Events { get; init; }

    /// <summary>
    /// Build the after-action report of a battle. Pure observer: reads the state and the
    /// diagnostic records, mutates nothing, draws no randomness. <paramref name="label"/>
    /// names the battle in the report (the scenario / engagement name; defaults to
    /// "Battle").
    /// </summary>
    public static AarReport Of(BattleSimulation sim, string label = "Battle")
    {
        ArgumentNullException.ThrowIfNull(sim);

        var kills = new List<AarKill>();
        foreach (var s in sim.ShotRecords)
        {
            if (s.Outcome != ShotOutcome.Kill || s.TargetId is not { } targetId)
                continue;
            kills.Add(new AarKill
            {
                Time = s.Time,
                Weapon = s.WeaponName,
                LauncherId = s.LauncherId,
                Launcher = ResolveName(sim, s.LauncherId),
                LauncherFaction = s.LauncherFaction,
                TargetId = targetId,
                Target = ResolveName(sim, targetId),
                TargetFaction = s.TargetFaction,
                Decoyed = s.Decoyed,
            });
        }

        return new AarReport
        {
            Label = label,
            Seed = sim.Seed,
            Duration = sim.Time,
            BattleOver = sim.BattleOver,
            Result = sim.Result,
            Outcome = EngagementOutcome.FromSimulation(label, sim.Seed, sim),
            Kills = kills,
            Events = sim.Events.ToList(),
        };
    }

    /// <summary>The events of one type, in recorded order (the timeline's filter view).</summary>
    public IReadOnlyList<SimEvent> EventsOf(SimEventType type) =>
        Events.Where(e => e.Type == type).ToList();

    /// <summary>The radio-call timeline — the tactical net as the battle heard it.</summary>
    public IReadOnlyList<SimEvent> RadioCalls => EventsOf(SimEventType.Radio);

    /// <summary>Resolve an entity id to its display name: an aircraft's callsign (the radio
    /// identity — dead aircraft stay in the lists, so a kill's victim resolves), a ground
    /// unit's or ship's name. Defensive <c>#id</c> when nothing resolves.</summary>
    private static string ResolveName(BattleSimulation sim, int id)
    {
        if (sim.GetAircraft(id) is { } a) return a.Callsign;
        if (sim.GetGroundUnit(id) is { } g) return g.Name;
        if (sim.GetShip(id) is { } s) return s.Name;
        return $"#{id}";
    }
}
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;

namespace AirCombat.Web;

/// <summary>
/// Runs a battle and turns its state into renderable frames. This is the front-end's bridge
/// to the simulation: it builds a <see cref="BattleSimulation"/> from a named scenario (using
/// the embedded <see cref="DataCatalog"/>), advances it one fixed step at a time
/// (<see cref="Step"/>), and snapshots it into a <see cref="FrameData"/> (<see cref="BuildFrame"/>)
/// for the view. The sim is deterministic for a given seed, so the same scenario + seed always
/// plays out identically — the web viewer shows the exact same battle the terminal would.
/// </summary>
public sealed class BattleRunner
{
    /// <summary>The fixed timestep (seconds), matching the terminal's 0.1 s tick.</summary>
    public const double TickDt = 0.1;

    /// <summary>The scenario names the viewer can run.</summary>
    public static readonly string[] ScenarioNames = { "skirmish", "modern" };

    /// <summary>The battle being run.</summary>
    public BattleSimulation Sim { get; }

    /// <summary>The scenario this battle was built from.</summary>
    public string ScenarioName { get; }

    public BattleRunner(DataCatalog data, string scenarioName, int seed)
    {
        ScenarioName = scenarioName;
        Sim = BuildScenario(data, scenarioName, seed);
    }

    /// <summary>
    /// Build a battle for the named scenario. <c>skirmish</c> is the built-in two-vs-two
    /// Fencer dogfight; <c>modern</c> fields the full data-driven roster in a multi-type
    /// battle. Both resolve their weapons against the data-driven missile catalog.
    /// </summary>
    public static BattleSimulation BuildScenario(DataCatalog data, string scenarioName, int seed)
    {
        var scenario = scenarioName switch
        {
            "modern" => Scenarios.ModernBattle(data.Aircraft, seed),
            _ => Scenarios.Skirmish(data.Aircraft["Fencer"], seed),
        };
        return scenario.WithMissileCatalog(data.Missiles).Build();
    }

    /// <summary>Advance the battle by one fixed step (a no-op once it is over).</summary>
    public void Step() => Sim.Tick(TickDt);

    /// <summary>
    /// Snapshot the current battle state into a <see cref="FrameData"/> for the view. Pure
    /// read: it never mutates the sim, so it is safe to call any number of times per tick.
    /// </summary>
    public FrameData BuildFrame()
    {
        var area = Sim.Area;
        var entities = new List<EntityData>();
        foreach (var e in Sim.AllEntities)
        {
            entities.Add(new EntityData
            {
                Id = e.Id,
                // Aircraft are identified by their unique callsign ("Viper 1"); every other
                // kind uses its plain name (unit name, missile type).
                Name = e is Aircraft a ? a.Callsign : e.Name,
                Kind = (int)e.Kind,
                Faction = (int)e.Faction,
                X = e.Pos.X,
                Y = e.Pos.Y,
                Z = e.Pos.Z,
                Alive = e.Alive,
                Integrity = e.Integrity,
                Airspeed = e.Airspeed,
                Heading = e.Heading,
            });
        }

        // The most recent events (newest last), formatted for the HUD log.
        const int maxEvents = 8;
        var events = new List<string>();
        var start = Math.Max(0, Sim.Events.Count - maxEvents);
        for (var i = start; i < Sim.Events.Count; i++)
        {
            var e = Sim.Events[i];
            events.Add($"{e.Time,6:F0}s  {e.Type,-9} {e.Message}");
        }

        return new FrameData
        {
            Time = Sim.Time,
            MapWidth = area.Width,
            MapDepth = area.Depth,
            BlueBaseX = area.BlueBase.X,
            BlueBaseY = area.BlueBase.Y,
            RedBaseX = area.RedBase.X,
            RedBaseY = area.RedBase.Y,
            BattleOver = Sim.BattleOver,
            Result = Sim.Result,
            Entities = entities.ToArray(),
            RecentEvents = events.ToArray(),
        };
    }
}

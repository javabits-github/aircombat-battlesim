using System.Globalization;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;

namespace AirCombat.Web;

/// <summary>
/// Runs a battle and turns its state into renderable frames. This is the front-end's bridge
/// to the simulation: it builds a <see cref="BattleSimulation"/> from a named scenario (using
/// the embedded <see cref="DataCatalog"/>), advances it one fixed step at a time
/// (<see cref="Step"/>), and snapshots it into a <see cref="FrameData"/> (<see cref="BuildFrame"/>)
/// for the view. The sim is deterministic for a given seed, so the same scenario + seed always
/// plays out identically - the web viewer shows the exact same battle the terminal would.
/// </summary>
public sealed class BattleRunner
{
    /// <summary>The fixed timestep (seconds), matching the terminal's 0.1 s tick.</summary>
    public const double TickDt = 0.1;

    /// <summary>The scenario names the viewer can run.</summary>
    public static readonly string[] ScenarioNames = { "skirmish", "modern" };

    /// <summary>The map name for the era-default (flat) map.</summary>
    public const string DefaultMap = "default";

    /// <summary>The number of cells per side when sampling the terrain for rendering.</summary>
    private const int TerrainGrid = 40;

    // T3.4(f): the HUD event log renders in the user's browser - invariant culture.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The battle being run.</summary>
    public BattleSimulation Sim { get; }

    /// <summary>The scenario this battle was built from.</summary>
    public string ScenarioName { get; }

    /// <summary>The map this battle runs over (see <see cref="DefaultMap"/>).</summary>
    public string MapName { get; }

    /// <summary>The sampled terrain grid (shared by every frame), or null for a flat map.</summary>
    private double[][]? _terrainGrid;
    private double _terrainMax;

    public BattleRunner(DataCatalog data, string scenarioName, int seed, string mapName = DefaultMap, double scale = 1.0)
        : this(BuildScenario(data, scenarioName, seed, mapName, scale), scenarioName, mapName)
    {
    }

    private BattleRunner(BattleSimulation sim, string scenarioName, string mapName)
    {
        ScenarioName = scenarioName;
        MapName = mapName;
        Sim = sim;
        SampleTerrain();
    }

    /// <summary>
    /// Build a runner from an already-constructed <see cref="Scenario"/> (K2 - the
    /// scenario editor's Run path): the battle is the scenario's own, with no named-scenario
    /// factory and no scale knob (the editor's placements are already in the map's
    /// coordinates). The map name records what the scenario carries (the era default when
    /// it has no explicit area).
    /// </summary>
    public static BattleRunner FromScenario(Scenario scenario) =>
        new(scenario.Build(), scenario.Name, scenario.Area?.Name ?? DefaultMap);

    /// <summary>
    /// Build a battle for the named scenario. <c>skirmish</c> is the built-in two-vs-two
    /// Fencer dogfight; <c>modern</c> fields the full data-driven roster in a multi-type
    /// battle. Both resolve their weapons against the data-driven missile catalog. A
    /// non-default <paramref name="mapName"/> runs the battle over that map's terrain.
    /// </summary>
    /// <param name="scale">
    /// Battle-area scale factor for the <c>modern</c> scenario (x1 = the 400x400 km default;
    /// x0.1 = a 40x40 km box) - unit placements and the area scale with it. It only applies
    /// on the <see cref="DefaultMap"/> (flat) map: real maps are fixed-size (a real coastline
    /// can't be stretched) and <c>skirmish</c> is a fixed 40x40 dogfight, so any other
    /// scenario/map combination runs at x1. On a real map the unit placements are instead
    /// auto-scaled to that map's own size by <see cref="Scenario.WithArea"/>, so a 400x400
    /// map spreads the battle out rather than clustering both teams in one corner.
    /// </param>
    public static BattleSimulation BuildScenario(DataCatalog data, string scenarioName, int seed, string mapName = DefaultMap, double scale = 1.0)
    {
        // Scale is a geometry knob: it re-derives the unit placements and the area box, so it
        // only makes sense for the modern scenario on the flat default map (see the param docs).
        // On a real map the area is fixed, but WithArea auto-scales the placements to fit it.
        var effectiveScale = (scenarioName == "modern" && mapName == DefaultMap) ? scale : 1.0;
        var scenario = scenarioName switch
        {
            "modern" => Scenarios.ModernBattle(data.Aircraft, seed, effectiveScale),
            _ => Scenarios.Skirmish(data.Aircraft["Fencer"], seed),
        };
        scenario = scenario.WithMissileCatalog(data.Missiles);
        if (mapName != DefaultMap && data.Maps.TryGetValue(mapName, out var area))
            scenario = scenario.WithArea(area);
        return scenario.Build();
    }

    /// <summary>
    /// Sample the map's terrain on a regular grid covering the map, once. The terrain is
    /// static, so the result is shared by every frame (no per-frame sampling). A flat map
    /// yields null (the view then draws the flat ground diamond).
    /// </summary>
    private void SampleTerrain()
    {
        var (grid, max) = SampleTerrainGrid(Sim.Area);
        _terrainGrid = grid;
        _terrainMax = max;
    }

    /// <summary>
    /// The terrain sampling on its own (the scenario editor's placement view uses it for
    /// a map it has not built a battle over): a regular <c>[y][x]</c> grid covering the
    /// map and its maximum height. A flat map yields a null grid.
    /// </summary>
    public static (double[][]? Grid, double Max) SampleTerrainGrid(BattleArea area)
    {
        var terrain = area.Terrain;
        var sampled = new double[TerrainGrid][];
        var max = 0.0;
        for (var r = 0; r < TerrainGrid; r++)
        {
            sampled[r] = new double[TerrainGrid];
            for (var c = 0; c < TerrainGrid; c++)
            {
                // Grid is [y][x]: row 0 = south (y=0), so r maps to increasing y (north).
                var x = area.Width * (c + 0.5) / TerrainGrid;
                var y = area.Depth * (r + 0.5) / TerrainGrid;
                var h = terrain.HeightAt(x, y);
                sampled[r][c] = h;
                if (h > max) max = h;
            }
        }
        return (max > 0 ? sampled : null, max);
    }

    /// <summary>Advance the battle by one fixed step (a no-op once it is over).</summary>
    public void Step() => Sim.Tick(TickDt);

    /// <summary>
    /// Issue a general order to a squadron (the player is a general; the AI pilots execute
    /// it). Mirrors the terminal's command handler: <see cref="OrderKind.Engage"/> and
    /// <see cref="OrderKind.Move"/> take the squadron leader's nearest detected contact as
    /// the task point (falling back to the area center when the leader sees nothing - honest
    /// sensing, no god view); <see cref="OrderKind.Hold"/> and <see cref="OrderKind.Rtb"/>
    /// take no point. Returns false (a no-op) for an out-of-range or wiped-out squadron.
    /// </summary>
    public bool IssueOrder(int squadronIndex, OrderKind kind)
    {
        if (squadronIndex < 0 || squadronIndex >= Sim.Squadrons.Count) return false;
        var s = Sim.Squadrons[squadronIndex];
        if (s.IsWipedOut) return false;

        var order = kind switch
        {
            OrderKind.Engage or OrderKind.Move => new SquadronOrder
            {
                Kind = kind,
                Point = s.NearestContactPoint() ?? Sim.Area.Center,
            },
            _ => new SquadronOrder { Kind = kind },
        };
        s.SetOrder(Sim, order);
        return true;
    }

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
            events.Add(FormatEvent(Sim.Events[i]));
        }

        // The squadrons, for the HUD's selectable list (the interactivity seam).
        var squadrons = new List<SquadronData>(Sim.Squadrons.Count);
        for (var i = 0; i < Sim.Squadrons.Count; i++)
        {
            var s = Sim.Squadrons[i];
            squadrons.Add(new SquadronData
            {
                Index = i,
                Name = s.Name,
                Faction = (int)s.Faction,
                Order = (int)s.Order.Kind,
                Alive = s.Members.Count(m => m.Alive),
                Total = s.Members.Count,
                LeaderCallsign = s.Leader?.Callsign,
            });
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
            // The terrain is static, so every frame shares the same sampled grid.
            TerrainGrid = _terrainGrid,
            TerrainMaxHeight = _terrainMax,
            Squadrons = squadrons.ToArray(),
        };
    }

    /// <summary>
    /// Format one battle event as a log line - the battle time, the event type, and the
    /// message (the HUD's recent-events list and the after-action review's timeline share
    /// this line). Invariant culture: the log renders in the user's browser (T3.4(f)).
    /// </summary>
    public static string FormatEvent(SimEvent e) =>
        $"{e.Time.ToString("F0", Inv),6}s  {e.Type,-9} {e.Message}";

    /// <summary>
    /// Build the after-action report (K4) of this battle - the structured review the
    /// viewer's AAR panel presents: the headline result, the loss tally, the per-weapon
    /// performance, the kill timeline with its participants resolved to names, and the
    /// event stream as recorded. A pure read of the sim's state and diagnostic records
    /// (the same contract as <see cref="BuildFrame"/> - it never mutates, never draws):
    /// safe to call any time; mid-battle it reviews the partial picture, at
    /// <see cref="BattleSimulation.BattleOver"/> it is the full report. The label is the
    /// battle's scenario name.
    /// </summary>
    public AarReport BuildAar() => AarReport.Of(Sim, ScenarioName);
}

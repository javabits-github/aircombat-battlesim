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
/// plays out identically — the web viewer shows the exact same battle the terminal would.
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
    {
        ScenarioName = scenarioName;
        MapName = mapName;
        Sim = BuildScenario(data, scenarioName, seed, mapName, scale);
        SampleTerrain();
    }

    /// <summary>
    /// Build a battle for the named scenario. <c>skirmish</c> is the built-in two-vs-two
    /// Fencer dogfight; <c>modern</c> fields the full data-driven roster in a multi-type
    /// battle. Both resolve their weapons against the data-driven missile catalog. A
    /// non-default <paramref name="mapName"/> runs the battle over that map's terrain.
    /// </summary>
    /// <param name="scale">
    /// Battle-area scale factor for the <c>modern</c> scenario (×1 = the 40×40 km default;
    /// ×10 = a 400×400 km box) — unit placements and the area scale with it. It only applies
    /// on the <see cref="DefaultMap"/> (flat) map: real maps are fixed-size (a real coastline
    /// can't be stretched) and <c>skirmish</c> is a fixed 40×40 dogfight, so any other
    /// scenario/map combination runs at ×1. On a real map the unit placements are instead
    /// auto-scaled to that map's own size by <see cref="Scenario.WithArea"/>, so a 400×400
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
        var area = Sim.Area;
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
        _terrainGrid = max > 0 ? sampled : null;
        _terrainMax = max;
    }

    /// <summary>Advance the battle by one fixed step (a no-op once it is over).</summary>
    public void Step() => Sim.Tick(TickDt);

    /// <summary>
    /// Issue a general order to a squadron (the player is a general; the AI pilots execute
    /// it). Mirrors the terminal's command handler: <see cref="OrderKind.Engage"/> and
    /// <see cref="OrderKind.Move"/> take the squadron leader's nearest detected contact as
    /// the task point (falling back to the area center when the leader sees nothing — honest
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
                Point = NearestContactPoint(s) ?? Sim.Area.Center,
            },
            _ => new SquadronOrder { Kind = kind },
        };
        s.SetOrder(Sim, order);
        return true;
    }

    /// <summary>The nearest enemy contact in the squadron leader's sensor picture.</summary>
    private static Vec3? NearestContactPoint(Squadron s)
    {
        var leader = s.Leader;
        if (leader == null) return null;

        Vec3? best = null;
        var bestD = double.MaxValue;
        foreach (var c in leader.Contacts)
            if (c.Range < bestD) { bestD = c.Range; best = c.EstimatedPosition; }
        return best;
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
            var e = Sim.Events[i];
            events.Add($"{e.Time,6:F0}s  {e.Type,-9} {e.Message}");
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
}

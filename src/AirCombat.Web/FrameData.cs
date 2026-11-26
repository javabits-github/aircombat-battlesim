namespace AirCombat.Web;

/// <summary>
/// A snapshot of the battle for one rendered frame: the map, the bases, the outcome, and
/// every entity's projected-relevant state. This is the seam between the simulation
/// (<see cref="BattleRunner"/>) and the view (<see cref="BattleViewer"/>): the view renders
/// from this plain data and never touches the sim directly, so the rendering logic is
/// unit-testable in isolation.
/// </summary>
public sealed class FrameData
{
    /// <summary>Elapsed battle time (seconds).</summary>
    public double Time { get; init; }

    /// <summary>Map width (meters, along X / east).</summary>
    public double MapWidth { get; init; }

    /// <summary>Map depth (meters, along Y / north).</summary>
    public double MapDepth { get; init; }

    /// <summary>Blue airfield position (meters).</summary>
    public double BlueBaseX { get; init; }
    public double BlueBaseY { get; init; }

    /// <summary>Red airfield position (meters).</summary>
    public double RedBaseX { get; init; }
    public double RedBaseY { get; init; }

    /// <summary>Whether the battle has reached a decisive outcome.</summary>
    public bool BattleOver { get; init; }

    /// <summary>A human-readable result (e.g. "Blue wins") once the battle is over.</summary>
    public string? Result { get; init; }

    /// <summary>Every entity in the battle (alive and dead), for the map.</summary>
    public EntityData[] Entities { get; init; } = Array.Empty<EntityData>();

    /// <summary>The most recent battle events (newest last), for the HUD log.</summary>
    public string[] RecentEvents { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The terrain elevation grid for the map, <c>[y][x]</c> (row 0 = south) in meters,
    /// sampled on a regular grid covering the map. Null for a flat map. The view uses this
    /// to render the terrain surface and to place ground-level symbols (bases, drop lines)
    /// on the terrain. The same array instance is shared by every frame (the terrain is
    /// static), so it is sampled once, not per frame.
    /// </summary>
    public double[][]? TerrainGrid { get; init; }

    /// <summary>The highest elevation in <see cref="TerrainGrid"/> (meters); 0 when flat.</summary>
    public double TerrainMaxHeight { get; init; }

    /// <summary>
    /// Every squadron in the battle, for the HUD's selectable squadron list (the
    /// interactivity seam: the player picks a squadron and issues it a general order).
    /// </summary>
    public SquadronData[] Squadrons { get; init; } = Array.Empty<SquadronData>();
}

/// <summary>
/// One squadron's state for the HUD: its identity, current order, and strength. The view
/// renders this as a selectable row and shows the current order; the player's order
/// buttons act on the selected squadron through <see cref="BattleRunner.IssueOrder"/>.
/// </summary>
public sealed class SquadronData
{
    /// <summary>The squadron's index in the battle's squadron list (the order key).</summary>
    public int Index { get; init; }

    /// <summary>The squadron name (e.g. "Viper").</summary>
    public string Name { get; init; } = "";

    /// <summary>The faction (the underlying enum value; see <see cref="AirCombat.Core.Air.Faction"/>).</summary>
    public int Faction { get; init; }

    /// <summary>The current order (the underlying enum value; see <see cref="AirCombat.Core.Squadrons.OrderKind"/>).</summary>
    public int Order { get; init; }

    /// <summary>The number of surviving members.</summary>
    public int Alive { get; init; }

    /// <summary>The total number of members.</summary>
    public int Total { get; init; }

    /// <summary>The current leader's callsign (null once the squadron is wiped out).</summary>
    public string? LeaderCallsign { get; init; }
}

/// <summary>
/// One entity's state for rendering. Positions are in the local world frame (meters; +Y =
/// north, +Z = up); <see cref="Heading"/> is radians (0 = north, clockwise). <see cref="Kind"/>
/// and <see cref="Faction"/> are the underlying enum values as ints (see
/// <see cref="AirCombat.Core.Entities.EntityKind"/> and <see cref="AirCombat.Core.Air.Faction"/>).
/// </summary>
public sealed class EntityData
{
    public int Id { get; init; }
    /// <summary>
    /// Display name: the radio callsign for aircraft (e.g. "Viper 1"), the unit name for
    /// ground units and ships, the type name for missiles and bullets.
    /// </summary>
    public string Name { get; init; } = "";
    public int Kind { get; init; }
    public int Faction { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public bool Alive { get; init; }
    public double Integrity { get; init; }
    public double Airspeed { get; init; }
    public double Heading { get; init; }
}

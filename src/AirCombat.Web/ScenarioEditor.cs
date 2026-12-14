using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Web;

/// <summary>The kind of a unit placed in the scenario editor (for selection/drag).</summary>
public enum EditorUnitKind
{
    /// <summary>An air squadron (the unit the loadout + waypoint editors attach to).</summary>
    Squadron,
    /// <summary>A ground unit (radar or SAM site).</summary>
    Ground,
    /// <summary>A ship.</summary>
    Ship,
    /// <summary>Civilian (non-combatant) traffic.</summary>
    Civilian,
}

/// <summary>
/// Identifies one placed unit: its kind and its index in the editor's list of that kind.
/// The editor's lists are the unit store; a selection is a (kind, index) pair the drag
/// and property-panel operations act on.
/// </summary>
/// <param name="Kind">Which list the unit lives in.</param>
/// <param name="Index">The unit's index in that list.</param>
public readonly record struct EditorSelection(EditorUnitKind Kind, int Index);

/// <summary>
/// One air squadron placed in the editor: mutable state the UI edits (drag moves X/Y,
/// the property panel edits the rest). <see cref="Loadout"/> null = the airframe's
/// default weapons; set = an explicit override (the SEAD-sortie case the plan names).
/// </summary>
public sealed class EditorSquadron
{
    /// <summary>Squadron name (the aircraft callsigns derive from it: "<c>Name 1</c>", ...).</summary>
    public string Name { get; set; } = "Flight";
    /// <summary>Which side the squadron fights for.</summary>
    public Faction Faction { get; set; } = Faction.Blue;
    /// <summary>The airframe (resolved by the UI from the roster; set on add).</summary>
    public AircraftModel Model { get; set; } = null!;
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; set; } = 4;
    /// <summary>Pilot skill 0..1.</summary>
    public double Skill { get; set; } = 0.55;
    /// <summary>Ground-plane X (east, meters) - the drag target.</summary>
    public double X { get; set; }
    /// <summary>Ground-plane Y (north, meters) - the drag target.</summary>
    public double Y { get; set; }
    /// <summary>The start altitude (meters, Z).</summary>
    public double Altitude { get; set; } = 8_000;
    /// <summary>The preferred combat altitude (meters); null = the sim's default.</summary>
    public double? CombatAltitude { get; set; }
    /// <summary>The squadron's rules of engagement (I3).</summary>
    public Roe Roe { get; set; } = Roe.HostilesOnly;
    /// <summary>The initial order kind (defaults to Hold).</summary>
    public OrderKind Order { get; set; } = OrderKind.Hold;
    /// <summary>The order's waypoint (for Move); null = none.</summary>
    public Vec3? Waypoint { get; set; }
    /// <summary>The weapons loadout override; null = the airframe's default weapons.</summary>
    public Loadout? Loadout { get; set; }
}

/// <summary>One ground unit placed in the editor (radar or SAM site; fixed or mobile).</summary>
public sealed class EditorGroundUnit
{
    /// <summary>Unit name.</summary>
    public string Name { get; set; } = "Unit";
    /// <summary>Which side the unit belongs to.</summary>
    public Faction Faction { get; set; } = Faction.Blue;
    /// <summary>Ground-plane X (east, meters) - the drag target.</summary>
    public double X { get; set; }
    /// <summary>Ground-plane Y (north, meters) - the drag target.</summary>
    public double Y { get; set; }
    /// <summary>Radar or SAM site.</summary>
    public GroundUnitKind Kind { get; set; } = GroundUnitKind.SamSite;
    /// <summary>Radar range in m.</summary>
    public double RadarRange { get; set; } = 60_000;
    /// <summary>Antenna elevation above ground in m.</summary>
    public double Height { get; set; } = 50;
    /// <summary>Missiles loaded at deployment (SAM sites).</summary>
    public int Missiles { get; set; } = 8;
    /// <summary>Reload time in seconds.</summary>
    public double ReloadTime { get; set; } = 90;
    /// <summary>Maximum speed in m/s (0 = fixed; &gt; 0 fields a mobile vehicle).</summary>
    public double MaxSpeed { get; set; }
}

/// <summary>One ship placed in the editor.</summary>
public sealed class EditorShip
{
    /// <summary>Ship name.</summary>
    public string Name { get; set; } = "Ship";
    /// <summary>Which side the ship belongs to.</summary>
    public Faction Faction { get; set; } = Faction.Blue;
    /// <summary>Ground-plane X (east, meters) - the drag target.</summary>
    public double X { get; set; }
    /// <summary>Ground-plane Y (north, meters) - the drag target.</summary>
    public double Y { get; set; }
    /// <summary>Heading in degrees (0 = north, clockwise; the UI edits degrees,
    /// <see cref="ScenarioEditor.BuildScenario"/> converts to the spec's radians).</summary>
    public double Heading { get; set; }
    /// <summary>Maximum speed in m/s.</summary>
    public double MaxSpeed { get; set; } = 15.0;
    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; set; } = 100_000;
    /// <summary>Area-defence SAMs loaded at deployment (I2); 0 = unarmed.</summary>
    public int Missiles { get; set; }
    /// <summary>Fire-control radar range in m (I2).</summary>
    public double RadarRange { get; set; } = 70_000;
}

/// <summary>
/// One civilian (non-combatant) traffic flight placed in the editor (I3): a pilot-less
/// transit, weaponless, stamped Neutral by the sensors.
/// </summary>
public sealed class EditorCivilian
{
    /// <summary>Callsign prefix (the aircraft are "<c>Name 1</c>", "<c>Name 2</c>", ...).</summary>
    public string Name { get; set; } = "Traffic";
    /// <summary>Which side the traffic belongs to (attribution only).</summary>
    public Faction Faction { get; set; } = Faction.Blue;
    /// <summary>The airframe (resolved by the UI from the roster; set on add).</summary>
    public AircraftModel Model { get; set; } = null!;
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; set; } = 1;
    /// <summary>Ground-plane X (east, meters) - the drag target.</summary>
    public double X { get; set; }
    /// <summary>Ground-plane Y (north, meters) - the drag target.</summary>
    public double Y { get; set; }
    /// <summary>The transit altitude (meters, Z).</summary>
    public double Altitude { get; set; } = 9_000;
    /// <summary>The transit heading in degrees (0 = north; converted to radians at build).</summary>
    public double Heading { get; set; }
    /// <summary>The transit speed (m/s).</summary>
    public double Speed { get; set; } = 200;
}

/// <summary>
/// K2 - the scenario editor's state and logic: the placements and options a user builds
/// in the web viewer, as pure data and pure functions (no Razor, no browser) so the whole
/// editor is unit-testable, following the repo's MapView/MapProjection pattern (the state
/// and math here; the component keeps only the mouse bookkeeping and the JS-interop calls).
///
/// <para>The editor mirrors the <see cref="Scenario"/> surface it can produce: squadrons
/// (with loadout overrides and Move waypoints), ground units, ships, and civilian traffic,
/// plus the battle options (era, seed, IFF, launch/sensor gates). <see cref="BuildScenario"/>
/// assembles those into the real spec types the simulation consumes, and the export is
/// <c>ScenarioLoader.ToJson</c> - the same scenario JSON format the core loader reads, so
/// an exported file round-trips to the same battle. Weather is not editor-settable (the
/// format carries clear only - every canonical scenario is clear).</para>
///
/// <para>Dragging works in two spaces: the component converts a mouse position to view
/// (SVG user-space) coordinates via the DOM, <see cref="HitTest"/> finds the unit under
/// the cursor in that space (screen-constant pick radius, correct at every zoom - the
/// aircraft symbols are drawn lifted by their altitude, and the hit test projects them
/// where they are drawn), and <see cref="MoveTo"/> takes the world position back (with
/// the altitude compensation the component computes) and clamps it to the map bounds.</para>
/// </summary>
public sealed class ScenarioEditor
{
    // --- The scenario-level options ---------------------------------------------------

    /// <summary>The scenario's display name.</summary>
    public string ScenarioName { get; set; } = "Edited scenario";

    /// <summary>The combat era (sets the default map size when no map is chosen).</summary>
    public Era Era { get; set; } = Era.Modern;

    /// <summary>The RNG seed.</summary>
    public int Seed { get; set; } = 20_261_116;

    /// <summary>Whether the battle runs the IFF / identification model (I3).</summary>
    public bool Iff { get; set; }

    /// <summary>Base launch aggressiveness (0..1).</summary>
    public double LaunchRangePct { get; set; } = 1.0;

    /// <summary>Base sensor-range gate (0..1).</summary>
    public double SensorRangePct { get; set; } = 0.95;

    // --- The placed units (the editor's stores) ---------------------------------------

    /// <summary>The air squadrons.</summary>
    public List<EditorSquadron> Squadrons { get; } = new();

    /// <summary>The ground units.</summary>
    public List<EditorGroundUnit> GroundUnits { get; } = new();

    /// <summary>The ships.</summary>
    public List<EditorShip> Ships { get; } = new();

    /// <summary>The civilian traffic.</summary>
    public List<EditorCivilian> Civilians { get; } = new();

    // --- Add / remove ------------------------------------------------------------------

    /// <summary>
    /// Add a squadron at (x, y) with the given airframe, and return it. The default name
    /// is faction-flavoured and unique within the faction ("Blue Flight", "Blue Flight 2").
    /// </summary>
    public EditorSquadron AddSquadron(Faction faction, AircraftModel model, double x, double y, double altitude = 8_000)
    {
        var n = Squadrons.Count(s => s.Faction == faction) + 1;
        var s = new EditorSquadron
        {
            Name = n == 1 ? $"{faction} Flight" : $"{faction} Flight {n}",
            Faction = faction,
            Model = model,
            X = x,
            Y = y,
            Altitude = altitude,
        };
        Squadrons.Add(s);
        return s;
    }

    /// <summary>Add a ground unit at (x, y) and return it (a SAM site by default).</summary>
    public EditorGroundUnit AddGroundUnit(Faction faction, double x, double y)
    {
        var g = new EditorGroundUnit
        {
            Name = $"{faction} SAM {GroundUnits.Count(g0 => g0.Faction == faction) + 1}",
            Faction = faction,
            X = x,
            Y = y,
        };
        GroundUnits.Add(g);
        return g;
    }

    /// <summary>Add a ship at (x, y) and return it (unarmed by default).</summary>
    public EditorShip AddShip(Faction faction, double x, double y)
    {
        var sh = new EditorShip
        {
            Name = $"{faction} Ship {Ships.Count(s => s.Faction == faction) + 1}",
            Faction = faction,
            X = x,
            Y = y,
        };
        Ships.Add(sh);
        return sh;
    }

    /// <summary>Add a civilian traffic flight at (x, y) and return it.</summary>
    public EditorCivilian AddCivilian(Faction faction, AircraftModel model, double x, double y, double altitude = 9_000)
    {
        var c = new EditorCivilian
        {
            Name = $"Traffic {Civilians.Count + 1}",
            Faction = faction,
            Model = model,
            X = x,
            Y = y,
            Altitude = altitude,
        };
        Civilians.Add(c);
        return c;
    }

    /// <summary>Remove the unit a selection identifies (a no-op for an out-of-range one).</summary>
    public void Remove(EditorSelection sel)
    {
        switch (sel.Kind)
        {
            case EditorUnitKind.Squadron when InRange(Squadrons.Count, sel.Index):
                Squadrons.RemoveAt(sel.Index);
                break;
            case EditorUnitKind.Ground when InRange(GroundUnits.Count, sel.Index):
                GroundUnits.RemoveAt(sel.Index);
                break;
            case EditorUnitKind.Ship when InRange(Ships.Count, sel.Index):
                Ships.RemoveAt(sel.Index);
                break;
            case EditorUnitKind.Civilian when InRange(Civilians.Count, sel.Index):
                Civilians.RemoveAt(sel.Index);
                break;
        }
    }

    private static bool InRange(int count, int index) => index >= 0 && index < count;

    // --- Positions (for the drag + the preview frame) ----------------------------------

    /// <summary>The unit's ground-plane position (meters), by selection.</summary>
    public (double X, double Y) PositionOf(EditorSelection sel) => sel.Kind switch
    {
        EditorUnitKind.Squadron => (Squadrons[sel.Index].X, Squadrons[sel.Index].Y),
        EditorUnitKind.Ground => (GroundUnits[sel.Index].X, GroundUnits[sel.Index].Y),
        EditorUnitKind.Ship => (Ships[sel.Index].X, Ships[sel.Index].Y),
        EditorUnitKind.Civilian => (Civilians[sel.Index].X, Civilians[sel.Index].Y),
        _ => throw new ArgumentOutOfRangeException(nameof(sel), sel, "Unknown unit kind."),
    };

    /// <summary>
    /// The altitude (meters) the unit's symbol is drawn at - the squadron's/civilian's
    /// flight altitude, 0 for ground units and ships. The drag uses it to keep the symbol
    /// under the cursor (the isometric projection lifts it straight up by this amount).
    /// </summary>
    public double AltitudeOf(EditorSelection sel) => sel.Kind switch
    {
        EditorUnitKind.Squadron => Squadrons[sel.Index].Altitude,
        EditorUnitKind.Civilian => Civilians[sel.Index].Altitude,
        _ => 0,
    };

    // --- Hit test + drag (pure geometry; the component supplies the projection) --------

    /// <summary>
    /// The unit under a view (SVG user-space) point, or null: the nearest symbol whose
    /// projected position is within <paramref name="radiusView"/> view units of
    /// (<paramref name="viewX"/>, <paramref name="viewY"/>). Aircraft are hit-tested
    /// where they are drawn (lifted by their altitude), ahead of the ground/ship layer -
    /// the same draw order the renderer uses, so the topmost symbol wins. The radius is
    /// in view units (screen-constant): the pick feels the same at every zoom.
    /// </summary>
    public EditorSelection? HitTest(MapProjection proj, double viewX, double viewY, double radiusView)
    {
        EditorSelection? best = null;
        var bestDist = radiusView;

        // Aircraft first (the top draw layer): squadrons, then civilian traffic.
        for (var i = 0; i < Squadrons.Count; i++)
        {
            var s = Squadrons[i];
            if (Closer(proj, s.X, s.Y, s.Altitude, viewX, viewY, ref bestDist))
                best = new EditorSelection(EditorUnitKind.Squadron, i);
        }
        for (var i = 0; i < Civilians.Count; i++)
        {
            var c = Civilians[i];
            if (Closer(proj, c.X, c.Y, c.Altitude, viewX, viewY, ref bestDist))
                best = new EditorSelection(EditorUnitKind.Civilian, i);
        }

        // Then the ground layer: ground units, then ships.
        for (var i = 0; i < GroundUnits.Count; i++)
        {
            var g = GroundUnits[i];
            if (Closer(proj, g.X, g.Y, 0, viewX, viewY, ref bestDist))
                best = new EditorSelection(EditorUnitKind.Ground, i);
        }
        for (var i = 0; i < Ships.Count; i++)
        {
            var sh = Ships[i];
            if (Closer(proj, sh.X, sh.Y, 0, viewX, viewY, ref bestDist))
                best = new EditorSelection(EditorUnitKind.Ship, i);
        }

        return best;
    }

    private static bool Closer(MapProjection proj, double wx, double wy, double wz,
        double viewX, double viewY, ref double bestDist)
    {
        var (px, py) = proj.Project(wx, wy, wz);
        var d = Math.Sqrt((px - viewX) * (px - viewX) + (py - viewY) * (py - viewY));
        if (d > bestDist) return false;
        bestDist = d;
        return true;
    }

    /// <summary>
    /// The world (ground-plane) position under a view-space cursor point, for a symbol
    /// drawn at <paramref name="altitude"/>: the isometric projection lifts the symbol
    /// straight up by <c>altitude x view-units-per-meter</c>, so the ground point the
    /// user is really pointing at (the one that keeps the symbol under the cursor) sits
    /// that much lower on screen. This is the drag's coordinate conversion - feeding the
    /// result to <see cref="MoveTo"/> makes a lifted symbol follow the mouse exactly.
    /// </summary>
    public static (double X, double Y) WorldUnderCursor(MapProjection proj, double viewX, double viewY, double altitude) =>
        proj.Unproject(viewX, viewY + altitude * proj.ViewUnitsPerMeter);

    /// <summary>
    /// Move the selected unit to a world (ground-plane) position, clamped to the map
    /// bounds ([0, width] x [0, depth]). The altitude is unchanged (the component already
    /// applied the drag's altitude compensation when it converted the cursor to world).
    /// </summary>
    public void MoveTo(EditorSelection sel, double x, double y, double mapWidth, double mapDepth)
    {
        var cx = Math.Clamp(x, 0, mapWidth);
        var cy = Math.Clamp(y, 0, mapDepth);
        switch (sel.Kind)
        {
            case EditorUnitKind.Squadron when InRange(Squadrons.Count, sel.Index):
                Squadrons[sel.Index].X = cx;
                Squadrons[sel.Index].Y = cy;
                break;
            case EditorUnitKind.Ground when InRange(GroundUnits.Count, sel.Index):
                GroundUnits[sel.Index].X = cx;
                GroundUnits[sel.Index].Y = cy;
                break;
            case EditorUnitKind.Ship when InRange(Ships.Count, sel.Index):
                Ships[sel.Index].X = cx;
                Ships[sel.Index].Y = cy;
                break;
            case EditorUnitKind.Civilian when InRange(Civilians.Count, sel.Index):
                Civilians[sel.Index].X = cx;
                Civilians[sel.Index].Y = cy;
                break;
        }
    }

    /// <summary>
    /// Clamp every unit into the (possibly new) map bounds - called when the editor
    /// switches maps, so a placement designed for one box stays inside the next.
    /// </summary>
    public void ClampAll(double mapWidth, double mapDepth)
    {
        foreach (var s in Squadrons) { s.X = Math.Clamp(s.X, 0, mapWidth); s.Y = Math.Clamp(s.Y, 0, mapDepth); }
        foreach (var g in GroundUnits) { g.X = Math.Clamp(g.X, 0, mapWidth); g.Y = Math.Clamp(g.Y, 0, mapDepth); }
        foreach (var sh in Ships) { sh.X = Math.Clamp(sh.X, 0, mapWidth); sh.Y = Math.Clamp(sh.Y, 0, mapDepth); }
        foreach (var c in Civilians) { c.X = Math.Clamp(c.X, 0, mapWidth); c.Y = Math.Clamp(c.Y, 0, mapDepth); }
    }

    // --- Build: the editor state -> the real scenario ------------------------------------

    /// <summary>
    /// Assemble the editor state into a runnable-shaped <see cref="Scenario"/>. The map
    /// is the caller's resolved area (null = the era default - the same convention the
    /// viewer's map selector uses) and <paramref name="missiles"/> the battle's missile
    /// catalog (the airframes' default loadouts and the SAM sites resolve against it -
    /// the editor's own loadout overrides hold types from this same catalog). The specs
    /// are the core's own types, so <see cref="Scenario.Build"/> consumes them unchanged
    /// and the export (<c>ScenarioLoader.ToJson</c>) is a true round-trip.
    /// </summary>
    public Scenario BuildScenario(BattleArea? area, MissileCatalog missiles)
    {
        return new Scenario
        {
            Name = ScenarioName,
            Era = Era,
            Area = area,
            Seed = Seed,
            Iff = Iff,
            LaunchRangePct = LaunchRangePct,
            SensorRangePct = SensorRangePct,
            MissileCatalog = missiles,
            Squadrons = Squadrons.Select(s => new SquadronSpec
            {
                Name = s.Name,
                Faction = s.Faction,
                Model = s.Model,
                Loadout = s.Loadout,
                Start = new Vec3(s.X, s.Y, s.Altitude),
                Order = new SquadronOrder { Kind = s.Order, Point = s.Waypoint },
                Skill = s.Skill,
                Count = s.Count,
                CombatAltitude = s.CombatAltitude,
                Roe = s.Roe,
            }).ToList(),
            GroundUnits = GroundUnits.Select(g => new GroundUnitSpec
            {
                Name = g.Name,
                Faction = g.Faction,
                Position = new Vec3(g.X, g.Y, 0),
                Kind = g.Kind,
                RadarRange = g.RadarRange,
                Height = g.Height,
                Missiles = g.Missiles,
                ReloadTime = g.ReloadTime,
                MaxSpeed = g.MaxSpeed,
            }).ToList(),
            Ships = Ships.Select(sh => new ShipSpec
            {
                Name = sh.Name,
                Faction = sh.Faction,
                Position = new Vec3(sh.X, sh.Y, 0),
                Heading = sh.Heading * Math.PI / 180, // editor holds degrees; the spec wants radians
                MaxSpeed = sh.MaxSpeed,
                FuelCapacity = sh.FuelCapacity,
                Missiles = sh.Missiles,
                RadarRange = sh.RadarRange,
            }).ToList(),
            Civilians = Civilians.Select(c => new CivilianSpec
            {
                Name = c.Name,
                Faction = c.Faction,
                Model = c.Model,
                Start = new Vec3(c.X, c.Y, c.Altitude),
                Heading = c.Heading * Math.PI / 180, // editor holds degrees; the spec wants radians
                Speed = c.Speed,
                Count = c.Count,
            }).ToList(),
        };
    }
}

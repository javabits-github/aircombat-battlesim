using System.Globalization;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Frontend.Shared;

namespace AirCombat.Web;

/// <summary>
/// One symbol to draw on the map: a projected position, a size, a color, a shape, a draw
/// layer (so ground is painted before missiles, missiles before aircraft), and the SVG
/// transform that places it - a translate to the projected point, the isometric ground-plane
/// matrix, and (for aircraft) a heading rotation. Produced by <see cref="MapRenderer.Render"/>;
/// rendered to SVG by <see cref="BattleViewer"/>.
/// </summary>
public sealed class Drawable
{
    /// <summary>The source entity's id (for keyed rendering and tests).</summary>
    public int Id { get; init; }
    /// <summary>Projected SVG x coordinate (at the entity's altitude).</summary>
    public double Px { get; init; }
    /// <summary>Projected SVG y coordinate (at the entity's altitude).</summary>
    public double Py { get; init; }
    /// <summary>Projected SVG y of the entity's ground point (for the altitude drop line).</summary>
    public double GroundPy { get; init; }
    /// <summary>Symbol size in SVG units (altitude-scaled for aircraft).</summary>
    public double Size { get; init; }
    /// <summary>Fill color (a CSS color).</summary>
    public string Fill { get; init; } = "";
    /// <summary>Shape: "aircraft" | "wreck" | "missile" | "bullet" | "ground" | "ship".</summary>
    public string Shape { get; init; } = "";
    /// <summary>Heading in degrees (aircraft only; 0 = north, clockwise).</summary>
    public double HeadingDeg { get; init; }
    /// <summary>Draw layer (lower drawn first): 0 ground/ship, 1 missiles/bullets, 2 aircraft.</summary>
    public int Layer { get; init; }
    /// <summary>
    /// The SVG transform that places the symbol: a translate to the projected point, the
    /// isometric ground-plane matrix (so the shape lies foreshortened on the tilted plane),
    /// and a heading rotation for aircraft.
    /// </summary>
    public string Transform { get; init; } = "";
    /// <summary>A short identifying label (the aircraft's callsign), or empty for unlabeled symbols.</summary>
    public string Label { get; init; } = "";
    /// <summary>A fuller description for the hover tooltip, or empty.</summary>
    public string Tooltip { get; init; } = "";
}

/// <summary>
/// Turns a <see cref="FrameData"/> into the list of <see cref="Drawable"/>s for the map. Pure
/// (no rendering, no sim access) so the projection/sizing/coloring rules are unit-testable.
/// The isometric projection comes from <see cref="MapProjection"/>; each drawable carries the
/// SVG transform that lays it on the tilted ground plane.
/// </summary>
public static class MapRenderer
{
    // Palette.
    private const string Blue = "#3b82f6";
    private const string Red = "#ef4444";
    private const string Missile = "#94a3b8";
    private const string Bullet = "#cbd5e1";
    private const string Wreck = "#64748b";

    // T3.4(f): transforms and tooltips are rendered in the user's browser - invariant culture.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Convert every entity in the frame into a drawable, ordered by draw layer. When
    /// <paramref name="proj"/> is supplied (the view's current projection, carrying the
    /// zoom/pan) it is used; otherwise a fresh auto-fit projection is built.
    /// </summary>
    public static List<Drawable> Render(FrameData frame, MapProjection? proj = null)
    {
        proj ??= new MapProjection(frame.MapWidth, frame.MapDepth);
        // The terrain surface (null for a flat map): altitude drop lines land on the
        // ground at the entity's (x, y), which is the terrain height, not sea level.
        var terrain = frame.TerrainGrid is { } grid
            ? new TerrainSampler(grid, frame.MapWidth, frame.MapDepth)
            : null;
        var list = new List<Drawable>(frame.Entities.Length);

        foreach (var e in frame.Entities)
        {
            var (px, py) = proj.Project(e.X, e.Y, e.Z);
            var groundZ = terrain?.HeightAt(e.X, e.Y) ?? 0;
            var (_, groundPy) = proj.Project(e.X, e.Y, groundZ);
            var isBlue = e.Faction == (int)Faction.Blue;
            var factionColor = isBlue ? Blue : Red;
            var factionName = isBlue ? "Blue" : "Red";
            var headingDeg = e.Heading * 180 / Math.PI;
            // Place the symbol at its projected point, on the tilted ground plane. (The
            // negative heading rotation orients the dart: 0 = north, clockwise.)
            var place = $"translate({px.ToString("F1", Inv)},{py.ToString("F1", Inv)}) {MapProjection.PlaneMatrix}";

            Drawable? d = e.Kind switch
            {
                // Aircraft: a heading-oriented dart lying on the isometric plane, sized by
                // altitude, labeled with its callsign. A dead jet is a crash marker.
                (int)EntityKind.Aircraft => e.Alive
                    ? new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = factionColor,
                        Shape = "aircraft", Size = 7 * (1 + e.Z / 15_000), HeadingDeg = headingDeg,
                        Transform = place + $" rotate({(-headingDeg).ToString("F1", Inv)})", Layer = 2,
                        Label = e.Name,
                        Tooltip = $"{e.Name} — {factionName} — {HudUnits.Feet(e.Z).ToString("F0", Inv)} ft — {HudUnits.Knots(e.Airspeed).ToString("F0", Inv)} kt — hdg {headingDeg.ToString("F0", Inv)}°" }
                    : new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = Wreck,
                        Shape = "wreck", Size = 5, Transform = place, Layer = 2,
                        Label = e.Name,
                        Tooltip = $"{e.Name} — destroyed" },

                // Missiles and bullets: small dots; only the live ones are drawn (dead = spent).
                (int)EntityKind.Missile when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = Missile,
                        Shape = "missile", Size = 2.5, Transform = place, Layer = 1 },
                (int)EntityKind.Bullet when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = Bullet,
                        Shape = "bullet", Size = 1.5, Transform = place, Layer = 1 },

                // Ground stations and vehicles: squares in the faction color (only while alive).
                (int)EntityKind.GroundStation when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = factionColor,
                        Shape = "ground", Size = 5, Transform = place, Layer = 0 },
                (int)EntityKind.GroundVehicle when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = factionColor,
                        Shape = "ground", Size = 4, Transform = place, Layer = 0 },

                // Ships: larger rectangles in the faction color (only while alive).
                (int)EntityKind.Ship when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, GroundPy = groundPy, Fill = factionColor,
                        Shape = "ship", Size = 8, Transform = place, Layer = 0 },

                _ => null, // dead missiles/bullets/ground/ship, or an unknown kind: not drawn
            };

            if (d is not null) list.Add(d);
        }

        // Paint in layer order (ground, then missiles/bullets, then aircraft on top).
        list.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        return list;
    }
}

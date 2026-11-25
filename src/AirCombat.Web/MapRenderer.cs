using AirCombat.Core.Air;
using AirCombat.Core.Entities;

namespace AirCombat.Web;

/// <summary>
/// One symbol to draw on the map: a projected position, a size, a color, a shape, and a
/// draw layer (so ground is painted before missiles, missiles before aircraft). Produced by
/// <see cref="MapRenderer"/>; rendered to SVG by <see cref="BattleViewer"/>.
/// </summary>
public sealed class Drawable
{
    /// <summary>The source entity's id (for keyed rendering and tests).</summary>
    public int Id { get; init; }
    /// <summary>Projected SVG x coordinate.</summary>
    public double Px { get; init; }
    /// <summary>Projected SVG y coordinate.</summary>
    public double Py { get; init; }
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
}

/// <summary>
/// Turns a <see cref="FrameData"/> into the list of <see cref="Drawable"/>s for the map. Pure
/// (no rendering, no sim access) so the projection/sizing/coloring rules are unit-testable.
/// </summary>
public static class MapRenderer
{
    // Palette.
    private const string Blue = "#3b82f6";
    private const string Red = "#ef4444";
    private const string Missile = "#94a3b8";
    private const string Bullet = "#cbd5e1";
    private const string Wreck = "#64748b";

    /// <summary>Convert every entity in the frame into a drawable, ordered by draw layer.</summary>
    public static List<Drawable> Render(FrameData frame)
    {
        var proj = new MapProjection(frame.MapWidth, frame.MapDepth);
        var list = new List<Drawable>(frame.Entities.Length);

        foreach (var e in frame.Entities)
        {
            var px = proj.X(e.X);
            var py = proj.Y(e.Y);
            var factionColor = e.Faction == (int)Faction.Blue ? Blue : Red;

            Drawable? d = e.Kind switch
            {
                // Aircraft: a heading-oriented dart, sized by altitude. A dead jet is a crash marker.
                (int)EntityKind.Aircraft => e.Alive
                    ? new Drawable { Id = e.Id, Px = px, Py = py, Fill = factionColor, Shape = "aircraft",
                        Size = 7 * (1 + e.Z / 15_000), HeadingDeg = e.Heading * 180 / Math.PI, Layer = 2 }
                    : new Drawable { Id = e.Id, Px = px, Py = py, Fill = Wreck, Shape = "wreck", Size = 5, Layer = 2 },

                // Missiles and bullets: small dots; only the live ones are drawn (dead = spent).
                (int)EntityKind.Missile when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, Fill = Missile, Shape = "missile", Size = 2.5, Layer = 1 },
                (int)EntityKind.Bullet when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, Fill = Bullet, Shape = "bullet", Size = 1.5, Layer = 1 },

                // Ground stations and vehicles: squares in the faction color (only while alive).
                (int)EntityKind.GroundStation when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, Fill = factionColor, Shape = "ground", Size = 5, Layer = 0 },
                (int)EntityKind.GroundVehicle when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, Fill = factionColor, Shape = "ground", Size = 4, Layer = 0 },

                // Ships: larger rectangles in the faction color (only while alive).
                (int)EntityKind.Ship when e.Alive
                    => new Drawable { Id = e.Id, Px = px, Py = py, Fill = factionColor, Shape = "ship", Size = 8, Layer = 0 },

                _ => null, // dead missiles/bullets/ground/ship, or an unknown kind: not drawn
            };

            if (d is not null) list.Add(d);
        }

        // Paint in layer order (ground, then missiles/bullets, then aircraft on top).
        list.Sort((a, b) => a.Layer.CompareTo(b.Layer));
        return list;
    }
}

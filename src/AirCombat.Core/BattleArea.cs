using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Combat era. The battle-area size scales with the era because engagement ranges do:
/// WWI/WWII dogfights are visual-range affairs (small area), cold-war/early-jet combat
/// is larger, and modern beyond-visual-range (BVR) combat is the largest.
/// </summary>
public enum Era
{
    /// <summary>WWI / WWII dogfight: ~100 sq km (10 × 10 km).</summary>
    WorldWarTwo,

    /// <summary>Cold war / early jet: ~400 sq km (20 × 20 km).</summary>
    ColdWar,

    /// <summary>Modern BVR: ~1600 sq km (40 × 40 km).</summary>
    Modern,
}

/// <summary>
/// The battle space: a rectangular area with two airfields and a terrain model.
/// This is the loadable "map" — see <see cref="MapLoader"/>.
/// </summary>
public sealed class BattleArea
{
    /// <summary>Display name of the map.</summary>
    public string Name { get; init; } = "Map";

    /// <summary>The combat era this map is sized for.</summary>
    public Era Era { get; init; } = Era.Modern;

    /// <summary>Width along X (meters).</summary>
    public required double Width { get; init; }

    /// <summary>Depth along Y (meters).</summary>
    public required double Depth { get; init; }

    /// <summary>Position of the blue airfield (meters).</summary>
    public required Vec3 BlueBase { get; init; }
    /// <summary>Position of the red airfield (meters).</summary>
    public required Vec3 RedBase { get; init; }

    /// <summary>Ground elevation model (flat by default).</summary>
    public ITerrain Terrain { get; init; } = FlatTerrain.Instance;

    /// <summary>
    /// The geographic frame for this map: converts local meters to WGS84 lat/lon/alt.
    /// Every entity reports its position through this, and the TacView exporter uses it.
    /// </summary>
    public GeoTransform Geo { get; init; } = new(0.0, 0.0, 0.0);

    /// <summary>The airfield position for a faction.</summary>
    public Vec3 BasePosition(Faction faction) => faction == Faction.Blue ? BlueBase : RedBase;

    /// <summary>The center of the map (meters; Z = 0).</summary>
    public Vec3 Center => new(Width / 2, Depth / 2, 0);

    /// <summary>Whether a point lies within the map's horizontal bounds.</summary>
    public bool Contains(Vec3 p) =>
        p.X >= 0 && p.X <= Width && p.Y >= 0 && p.Y <= Depth;

    /// <summary>Area size (meters) for an era: WWII 10×10, cold war 20×20, modern 40×40.</summary>
    public static (double width, double depth) SizeForEra(Era era) => era switch
    {
        Era.WorldWarTwo => (10_000, 10_000),
        Era.ColdWar => (20_000, 20_000),
        Era.Modern => (40_000, 40_000),
        _ => (20_000, 20_000),
    };

    /// <summary>Build a square area for an era with the two airfields at opposite corners.</summary>
    public static BattleArea ForEra(Era era)
    {
        var (w, d) = SizeForEra(era);
        return new BattleArea
        {
            Name = era.ToString(),
            Era = era,
            Width = w,
            Depth = d,
            BlueBase = new Vec3(w * 0.10, d * 0.10, 0),
            RedBase = new Vec3(w * 0.90, d * 0.90, 0),
            Terrain = FlatTerrain.Instance,
            // A documented, plausible maritime origin per era so era maps (and any TacView
            // export of them) are geographically meaningful rather than silently defaulting
            // to the Gulf of Guinea (0,0). These are generic theaters, not specific real
            // locations — a loaded map (MapLoader) carries its own explicit origin.
            Geo = era switch
            {
                Era.WorldWarTwo => new GeoTransform(48.0, -30.0), // North Atlantic
                Era.ColdWar => new GeoTransform(56.0, 8.0),       // North Sea
                _ => new GeoTransform(12.0, 115.0),               // South China Sea (modern)
            },
        };
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// JSON-serializable map definition. Load a map from a file with
/// <see cref="MapLoader.Load"/>. Example:
/// <code>
/// {
///   "name": "Coastal", "era": "Modern", "width": 40000, "depth": 40000,
///   "blueBase": [4000, 4000, 0], "redBase": [36000, 36000, 0],
///   "terrain": { "type": "flat" }
/// }
/// </code>
/// </summary>
public sealed class MapFile
{
    /// <summary>Display name of the map.</summary>
    public string Name { get; set; } = "Map";
    /// <summary>The combat era this map is sized for.</summary>
    public Era Era { get; set; } = Era.Modern;
    /// <summary>Map width along X (meters).</summary>
    public double Width { get; set; } = 20_000;
    /// <summary>Map depth along Y (meters).</summary>
    public double Depth { get; set; } = 20_000;
    /// <summary>Blue airfield position [x, y, z] (meters).</summary>
    public double[] BlueBase { get; set; } = { 2_000, 2_000, 0 };
    /// <summary>Red airfield position [x, y, z] (meters).</summary>
    public double[] RedBase { get; set; } = { 18_000, 18_000, 0 };
    /// <summary>Optional terrain description (flat or heightmap).</summary>
    public TerrainFile? Terrain { get; set; }

    /// <summary>WGS84 origin latitude (degrees) of the map's local (0,0) corner.</summary>
    public double OriginLat { get; set; }

    /// <summary>WGS84 origin longitude (degrees).</summary>
    public double OriginLon { get; set; }

    /// <summary>Origin altitude (meters) of the map's local Z=0 plane.</summary>
    public double OriginAlt { get; set; }

    /// <summary>JSON-serializable terrain description (flat or heightmap).</summary>
    public sealed class TerrainFile
    {
        /// <summary>"flat" or "heightmap".</summary>
        public string Type { get; set; } = "flat";

        /// <summary>
        /// For heightmap: the elevation grid in meters, <c>[y][x]</c> — each outer array
        /// is a row (a y-slice) and each inner array runs along x. All rows must have the
        /// same length. (X1: <see cref="HeightmapTerrain"/> samples this as [y][x].)
        /// </summary>
        public double[][]? Grid { get; set; }

        /// <summary>World X of grid cell (0,0) (meters).</summary>
        public double OriginX { get; set; }
        /// <summary>World Y of grid cell (0,0) (meters).</summary>
        public double OriginY { get; set; }
        /// <summary>Cell size in meters (square cells).</summary>
        public double CellSize { get; set; } = 1_000;
    }

    /// <summary>
    /// Convert this JSON file into a runtime <see cref="BattleArea"/>. The base coordinates
    /// must have at least 2 elements (a short array fails with a descriptive error instead
    /// of an IndexOutOfRangeException deep in ToBattleArea — X9). T3.4(e): the map's size
    /// must be positive (a zero/negative box would put every unit out of bounds), and a
    /// heightmap's cell size must be positive (a zero cell size would divide by zero in the
    /// bilinear sampler).
    /// </summary>
    public BattleArea ToBattleArea()
    {
        // X9: validate the base coordinates so a short array fails with a descriptive
        // error instead of an IndexOutOfRangeException deep in ToBattleArea.
        if (BlueBase is null || BlueBase.Length < 2)
            throw new InvalidDataException($"Map '{Name}': blueBase must have at least 2 elements (x, y).");
        if (RedBase is null || RedBase.Length < 2)
            throw new InvalidDataException($"Map '{Name}': redBase must have at least 2 elements (x, y).");

        // T3.4(e): the box must be a real box.
        if (Width <= 0)
            throw new InvalidDataException($"Map '{Name}': width must be positive (got {Width}).");
        if (Depth <= 0)
            throw new InvalidDataException($"Map '{Name}': depth must be positive (got {Depth}).");
        if (Math.Abs(OriginLat) > 90)
            throw new InvalidDataException($"Map '{Name}': originLat must be in [-90, 90] (got {OriginLat}).");
        if (Math.Abs(OriginLon) > 180)
            throw new InvalidDataException($"Map '{Name}': originLon must be in [-180, 180] (got {OriginLon}).");

        var terrain = Terrain?.Type switch
        {
            "heightmap" when Terrain.Grid is { Length: > 0 } => BuildHeightmap(Terrain),
            _ => FlatTerrain.Instance,
        };

        return new BattleArea
        {
            Name = Name,
            Era = Era,
            Width = Width,
            Depth = Depth,
            BlueBase = new Vec3(BlueBase[0], BlueBase[1], BlueBase.Length > 2 ? BlueBase[2] : 0),
            RedBase = new Vec3(RedBase[0], RedBase[1], RedBase.Length > 2 ? RedBase[2] : 0),
            Terrain = terrain,
            Geo = new GeoTransform(OriginLat, OriginLon, OriginAlt),
        };
    }

    private static ITerrain BuildHeightmap(TerrainFile t)
    {
        var rows = t.Grid!.Length;
        var cols = t.Grid[0].Length;
        if (cols == 0)
            throw new InvalidDataException("Map heightmap grid has zero columns.");
        // T3.4(e): a non-positive cell size would divide by zero in the bilinear sampler;
        // reject it here (the loader's exception type) before the terrain constructor sees it.
        if (t.CellSize <= 0)
            throw new InvalidDataException($"Map heightmap cellSize must be positive (got {t.CellSize}).");
        // X9: a ragged grid (rows of differing length) would otherwise throw a cryptic
        // IndexOutOfRangeException; fail with a descriptive error that names the row.
        for (var r = 0; r < rows; r++)
            if (t.Grid[r].Length != cols)
                throw new InvalidDataException(
                    $"Map heightmap row {r} has {t.Grid[r].Length} columns, expected {cols}.");

        var heights = new double[rows, cols];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
                heights[r, c] = t.Grid[r][c];
        return new HeightmapTerrain(heights, t.OriginX, t.OriginY, t.CellSize);
    }
}

/// <summary>Loads and generates <see cref="BattleArea"/> maps.</summary>
public static class MapLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        // The documented map format spells the era as a string ("Modern"); without this
        // converter System.Text.Json only accepts the numeric enum value and the example
        // in the type docs would fail to load.
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Load a map from a JSON file.</summary>
    public static BattleArea Load(string path)
    {
        var json = File.ReadAllText(path);
        var map = JsonSerializer.Deserialize<MapFile>(json, JsonOptions)
                  ?? throw new InvalidDataException($"Map file {path} is empty.");
        return map.ToBattleArea();
    }

    /// <summary>Load a map from a JSON string.</summary>
    public static BattleArea LoadJson(string json) =>
        JsonSerializer.Deserialize<MapFile>(json, JsonOptions)?.ToBattleArea()
        ?? throw new InvalidDataException("Map JSON is empty.");

    /// <summary>Generate a default square map for an era.</summary>
    public static BattleArea ForEra(Era era) => BattleArea.ForEra(era);
}

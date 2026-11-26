using System.Text.Json;
using System.Text.Json.Serialization;
using AirCombat.Core;

namespace AirCombat.MapGen;

/// <summary>
/// Assembles a sampled elevation grid into a <see cref="MapFile"/> and its JSON. Pure (no
/// I/O, no network) so the grid → map → JSON pipeline is unit-testable. The JSON matches the
/// documented map format (camelCase, string era, indented) so the output loads with
/// <see cref="MapLoader.Load"/>.
/// </summary>
public static class MapGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true,
    };

    /// <summary>
    /// Build a <see cref="MapFile"/> from the options and a sampled <c>[y][x]</c> elevation
    /// grid (row 0 = south). The map is square (<see cref="MapGenOptions.Size"/> on a side);
    /// the two airfields sit at the 10%/90% corners (the <c>BattleArea.ForEra</c> convention);
    /// the terrain is a heightmap whose cell size is the map size divided by the grid's
    /// resolution. Elevation values are rounded to 0.1 m (far finer than SRTM's ~16 m
    /// accuracy) to keep the file clean and free of floating-point noise.
    /// </summary>
    public static MapFile Build(MapGenOptions opts, double[][] grid)
    {
        var size = opts.Size;
        return new MapFile
        {
            Name = opts.Name,
            Era = opts.Era,
            Width = size,
            Depth = size,
            BlueBase = new[] { size * 0.10, size * 0.10, 0 },
            RedBase = new[] { size * 0.90, size * 0.90, 0 },
            OriginLat = opts.Lat,
            OriginLon = opts.Lon,
            OriginAlt = opts.Alt,
            Terrain = new MapFile.TerrainFile
            {
                Type = "heightmap",
                Grid = RoundGrid(grid),
                OriginX = 0,
                OriginY = 0,
                CellSize = size / grid.Length,
            },
        };
    }

    /// <summary>Serialize a <see cref="MapFile"/> to the documented (camelCase, indented) JSON.</summary>
    public static string ToJson(MapFile map) => JsonSerializer.Serialize(map, JsonOptions);

    /// <summary>Parse map JSON back into a <see cref="MapFile"/> (for round-trip checks).</summary>
    public static MapFile FromJson(string json) =>
        JsonSerializer.Deserialize<MapFile>(json, JsonOptions)
        ?? throw new InvalidDataException("Map JSON is empty.");

    /// <summary>Round each elevation to 0.1 m (see <see cref="Build"/>).</summary>
    private static double[][] RoundGrid(double[][] grid)
    {
        var rounded = new double[grid.Length][];
        for (var r = 0; r < grid.Length; r++)
        {
            rounded[r] = new double[grid[r].Length];
            for (var c = 0; c < grid[r].Length; c++)
                rounded[r][c] = Math.Round(grid[r][c], 1);
        }
        return rounded;
    }
}

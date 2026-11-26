using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AirCombat.MapGen;

/// <summary>
/// A source of elevation data for a map grid. Implementations return a <c>[y][x]</c> grid
/// (row 0 = south) of heights in meters, matching the sim's heightmap convention.
/// </summary>
public interface IElevationSource
{
    /// <summary>Sample the elevation grid for the given geometry.</summary>
    Task<double[][]> SampleAsync(MapGeometry geo, CancellationToken ct = default);
}

/// <summary>
/// Fetches real elevation from the OpenTopoData public API (SRTM 90m — the same source the
/// Samos map was built from). No API key is required; the free tier allows 100 requests/day,
/// so the grid is requested in batches of up to <see cref="BatchSize"/> locations with a
/// short delay between batches. Locations with no SRTM coverage (open ocean) come back
/// null and are treated as 0 (sea level).
/// </summary>
public sealed class OpenTopoDataSource : IElevationSource
{
    /// <summary>The OpenTopoData SRTM 90m endpoint.</summary>
    public const string Endpoint = "https://api.opentopodata.org/v1/srtm90m";

    /// <summary>Max locations per request (the free-tier limit).</summary>
    public const int BatchSize = 100;

    /// <summary>The pause between batches (be polite to the free tier).</summary>
    private static readonly TimeSpan BatchDelay = TimeSpan.FromMilliseconds(250);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <inheritdoc />
    public async Task<double[][]> SampleAsync(MapGeometry geo, CancellationToken ct = default)
    {
        var centers = geo.AllCellCenters();
        var grid = new double[geo.Cells][];
        for (var r = 0; r < geo.Cells; r++)
            grid[r] = new double[geo.Cells];

        for (var start = 0; start < centers.Length; start += BatchSize)
        {
            ct.ThrowIfCancellationRequested();
            var count = Math.Min(BatchSize, centers.Length - start);
            var url = BuildUrl(centers, start, count);
            var json = await Http.GetStringAsync(url, ct);
            var elevations = ParseResponse(json, count);
            for (var i = 0; i < count; i++)
            {
                var idx = start + i;
                grid[idx / geo.Cells][idx % geo.Cells] = elevations[i];
            }
            if (start + count < centers.Length)
                await Task.Delay(BatchDelay, ct);
        }
        return grid;
    }

    /// <summary>
    /// Build the request URL for a batch of cell centers: the endpoint plus a
    /// <c>locations=lat,lon;lat,lon;…</c> query (invariant culture, so the decimal point
    /// never collides with the comma that separates latitude from longitude).
    /// </summary>
    public static string BuildUrl((double Lat, double Lon)[] centers, int start, int count)
    {
        var sb = new StringBuilder(Endpoint + "?locations=");
        for (var i = start; i < start + count; i++)
        {
            if (i > start) sb.Append(';');
            sb.Append(centers[i].Lat.ToString("0.######", CultureInfo.InvariantCulture))
              .Append(',')
              .Append(centers[i].Lon.ToString("0.######", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Parse an OpenTopoData response body into a batch of elevations (meters). A null
    /// elevation (no SRTM coverage — open ocean) becomes 0 (sea level).
    /// </summary>
    public static double[] ParseResponse(string json, int expected)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("OpenTopoData response has no 'results' array.");
        if (results.GetArrayLength() != expected)
            throw new InvalidDataException(
                $"OpenTopoData returned {results.GetArrayLength()} results, expected {expected}.");

        var elevations = new double[expected];
        for (var i = 0; i < expected; i++)
        {
            var el = results[i];
            elevations[i] = el.TryGetProperty("elevation", out var e) && e.ValueKind == JsonValueKind.Number
                ? e.GetDouble()
                : 0.0; // no SRTM coverage (open ocean) → sea level
        }
        return elevations;
    }
}

/// <summary>
/// Reads the elevation grid from a local file: a CSV (one row per line, values separated by
/// commas or whitespace) or a JSON <c>[[...],[...]]</c> grid. The format is detected from
/// the first non-whitespace character ('[' = JSON, otherwise CSV). Works fully offline.
/// </summary>
public sealed class FileElevationSource : IElevationSource
{
    private readonly string _path;

    /// <summary>Create a source that reads the grid from <paramref name="path"/>.</summary>
    public FileElevationSource(string path) => _path = path;

    /// <inheritdoc />
    public async Task<double[][]> SampleAsync(MapGeometry geo, CancellationToken ct = default)
    {
        if (!File.Exists(_path))
            throw new FileNotFoundException($"Grid file not found: {_path}", _path);
        var text = await File.ReadAllTextAsync(_path, ct);
        var grid = ParseGrid(text);
        if (grid.Length != geo.Cells || grid[0].Length != geo.Cells)
            throw new InvalidDataException(
                $"Grid file is {grid.Length}×{grid[0].Length} but --cells is {geo.Cells}; pass --cells {grid.Length}.");
        return grid;
    }

    /// <summary>
    /// Parse a grid from CSV or JSON text (detected by the first non-whitespace character).
    /// CSV: one row per line, values separated by commas or whitespace, blank lines skipped.
    /// JSON: a <c>[[...],[...]]</c> array of rows.
    /// </summary>
    public static double[][] ParseGrid(string text)
    {
        var first = text.TrimStart();
        return first.StartsWith('[') ? ParseJsonGrid(first) : ParseCsvGrid(text);
    }

    private static double[][] ParseJsonGrid(string text)
    {
        var grid = JsonSerializer.Deserialize<double[][]>(text)
                   ?? throw new InvalidDataException("Grid JSON is empty.");
        ValidateGrid(grid);
        return grid;
    }

    private static double[][] ParseCsvGrid(string text)
    {
        var rows = new List<double[]>();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;
            var values = line.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                             .Select(v => double.Parse(v, CultureInfo.InvariantCulture))
                             .ToArray();
            if (values.Length == 0) continue;
            rows.Add(values);
        }
        var grid = rows.ToArray();
        if (grid.Length == 0)
            throw new InvalidDataException("Grid file has no data rows.");
        ValidateGrid(grid);
        return grid;
    }

    /// <summary>Reject a ragged grid (rows of differing length) with a descriptive error.</summary>
    private static void ValidateGrid(double[][] grid)
    {
        var cols = grid[0].Length;
        for (var r = 0; r < grid.Length; r++)
            if (grid[r].Length != cols)
                throw new InvalidDataException(
                    $"Grid row {r} has {grid[r].Length} columns, expected {cols}.");
    }
}

/// <summary>Creates an <see cref="IElevationSource"/> from the CLI options.</summary>
public static class ElevationSources
{
    /// <summary>
    /// Create the source named by <paramref name="source"/>: <c>api</c> (and its aliases
    /// <c>opentopodata</c>/<c>srtm</c>) → OpenTopoData; <c>file</c> → the local
    /// <paramref name="gridFile"/>.
    /// </summary>
    public static IElevationSource Create(string source, string? gridFile) => source.ToLowerInvariant() switch
    {
        "api" or "opentopodata" or "srtm" => new OpenTopoDataSource(),
        "file" => gridFile is null
            ? throw new ArgumentException("--source file requires --grid-file <path>.")
            : new FileElevationSource(gridFile),
        _ => throw new ArgumentException($"Unknown elevation source '{source}' (use 'api' or 'file')."),
    };
}

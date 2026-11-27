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

    /// <summary>
    /// The pause between batches. The public OpenTopoData instance is shared and rate-limited,
    /// so a short pause keeps a burst of batches from tripping the throttle (429s are also
    /// retried with backoff — see <see cref="GetWithRetryAsync"/>).
    /// </summary>
    private static readonly TimeSpan BatchDelay = TimeSpan.FromMilliseconds(500);

    private static readonly HttpClient DefaultHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly HttpClient _http;
    private readonly TimeSpan _retryBaseDelay;

    /// <summary>
    /// Create a source that fetches from the public OpenTopoData API.
    /// </summary>
    /// <param name="http">
    /// The HTTP client to use. Defaults to a shared client with a 30 s timeout; inject a
    /// custom one (e.g. backed by a fake <see cref="HttpMessageHandler"/>) to exercise the
    /// retry logic offline.
    /// </param>
    /// <param name="retryBaseDelay">
    /// The base of the exponential backoff: the pause before retry <c>n</c> is
    /// <c>retryBaseDelay × 2^(n+1)</c> (2 s, 4 s, 8 s, … at the default 1 s). Pass a
    /// shorter value (or zero) to test the retry logic without waiting.
    /// </param>
    public OpenTopoDataSource(HttpClient? http = null, TimeSpan? retryBaseDelay = null)
    {
        _http = http ?? DefaultHttp;
        _retryBaseDelay = retryBaseDelay ?? TimeSpan.FromSeconds(1);
    }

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
            var json = await GetWithRetryAsync(url, ct);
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
    /// GET a URL, retrying with exponential backoff on 429 (rate limit) and 5xx (server
    /// error). The public OpenTopoData instance is shared and throttles bursts, so a full
    /// grid fetch (many batches) can be rate-limited; backing off and retrying makes it
    /// resilient. Other 4xx responses (e.g. a malformed request) fail immediately.
    /// </summary>
    private async Task<string> GetWithRetryAsync(string url, CancellationToken ct, int maxRetries = 8)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var resp = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), ct);
            var status = (int)resp.StatusCode;
            if (status == 429 || status >= 500)
            {
                if (attempt >= maxRetries)
                    throw new InvalidDataException(
                        $"OpenTopoData request failed after {attempt + 1} attempts (HTTP {status}); " +
                        "the public API is rate-limited — try again later or use a smaller grid.");
                var delay = _retryBaseDelay * Math.Pow(2, attempt + 1); // 2s, 4s, 8s, … (at the 1 s base)
                var retryAfter = resp.Headers.RetryAfter;
                if (retryAfter?.Delta is { } d && d > delay) delay = d;
                await Task.Delay(delay, ct);
                continue;
            }
            resp.EnsureSuccessStatusCode(); // throws on other 4xx (a real error, don't retry)
            return await resp.Content.ReadAsStringAsync(ct);
        }
    }

    /// <summary>
    /// Build the request URL for a batch of cell centers: the endpoint plus a
    /// <c>locations=lat,lon|lat,lon|…</c> query. OpenTopoData separates multiple locations
    /// with a pipe <c>|</c> (not a semicolon); the comma separates latitude from longitude,
    /// so the decimal separator must be '.' (invariant culture) to avoid colliding with it.
    /// </summary>
    public static string BuildUrl((double Lat, double Lon)[] centers, int start, int count)
    {
        var sb = new StringBuilder(Endpoint + "?locations=");
        for (var i = start; i < start + count; i++)
        {
            if (i > start) sb.Append('|');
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

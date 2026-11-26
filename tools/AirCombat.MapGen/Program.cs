using System.Text;
using AirCombat.Core;
using AirCombat.MapGen;

var (opts, error) = MapGenCli.Parse(args);
if (error is not null)
{
    Console.Error.WriteLine(error);
    return error == MapGenCli.Help ? 0 : 1; // --help is not an error
}
if (opts is null)
    return 1;

// Resolve the output paths (default: data/maps/{name}.json + a sibling .svg preview).
var outPath = opts.Out ?? Path.Combine("data", "maps", KebabCase(opts.Name) + ".json");
var previewPath = opts.Preview ?? Path.ChangeExtension(outPath, ".svg");

// Create the elevation source and the geometry to sample.
IElevationSource source;
try
{
    source = ElevationSources.Create(opts.Source, opts.GridFile);
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

var geo = new MapGeometry(opts.Lat, opts.Lon, opts.Alt, opts.Size, opts.Cells);

// For the API source, show (and warn on) the request count against the free-tier budget.
if (opts.Source is "file")
{
    Console.WriteLine($"Reading {geo.Cells}×{geo.Cells} elevation grid from {opts.GridFile}…");
}
else
{
    var requests = (int)Math.Ceiling((double)geo.Cells * geo.Cells / OpenTopoDataSource.BatchSize);
    Console.WriteLine($"Sampling {geo.Cells}×{geo.Cells} elevation grid from OpenTopoData SRTM ({requests} request(s))…");
    if (requests > 100)
        Console.Error.WriteLine($"Warning: {requests} requests exceeds the free-tier daily budget (100/day).");
}

double[][] grid;
try
{
    grid = await source.SampleAsync(geo);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Elevation sampling failed: {ex.Message}");
    return 1;
}

// Build the map, write the JSON, and write the preview SVG.
var map = MapGenerator.Build(opts, grid);
await WriteAllTextAsync(outPath, MapGenerator.ToJson(map));
await WriteAllTextAsync(previewPath, PreviewRenderer.RenderSvg(map.Terrain!.Grid!, opts.Name, opts.Size, opts.Lat, opts.Lon));

// A short summary so the result is visible at a glance.
var n = grid.Length;
var min = double.MaxValue;
var max = double.MinValue;
var sea = 0;
for (var r = 0; r < n; r++)
    for (var c = 0; c < n; c++)
    {
        var h = grid[r][c];
        if (h < min) min = h;
        if (h > max) max = h;
        if (h <= 0) sea++;
    }

Console.WriteLine();
Console.WriteLine($"Map '{map.Name}' written.");
Console.WriteLine($"  Grid:        {n}×{n} (cell {map.Terrain.CellSize:0} m)");
Console.WriteLine($"  Elevation:   {min:0.0} m .. {max:0.0} m");
Console.WriteLine($"  Sea:         {100.0 * sea / (n * n):0.0}%");
Console.WriteLine($"  Map JSON:    {outPath}");
Console.WriteLine($"  Preview SVG: {previewPath}");
return 0;

// --- Helpers ---------------------------------------------------------------------------

// kebab-case a map name for the default file name ("Samos Strait" → "samos-strait").
static string KebabCase(string name)
{
    var parts = name.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var kebab = string.Join('-', parts.Select(p => p.ToLowerInvariant()));
    return kebab.Length > 0 ? kebab : "map";
}

// Write text to a path, creating its parent directory if needed.
static async Task WriteAllTextAsync(string path, string text)
{
    var dir = Path.GetDirectoryName(Path.GetFullPath(path));
    if (dir is not null)
        Directory.CreateDirectory(dir);
    await File.WriteAllTextAsync(path, text);
}

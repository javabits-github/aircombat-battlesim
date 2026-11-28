using AirCombat.Core;

namespace AirCombat.MapGen;

/// <summary>The parsed command-line options for the map generator.</summary>
public sealed record MapGenOptions
{
    /// <summary>Display name of the map (required).</summary>
    public required string Name { get; init; }

    /// <summary>WGS84 latitude (degrees) of the map's local (0,0) corner — its south-west corner (required).</summary>
    public required double Lat { get; init; }

    /// <summary>WGS84 longitude (degrees) of the map's local (0,0) corner (required).</summary>
    public required double Lon { get; init; }

    /// <summary>Origin altitude (meters) of the map's local Z=0 plane. Default 0 (sea level).</summary>
    public double Alt { get; init; } = 0.0;

    /// <summary>Map size (meters, square). Default 400000 (the modern-era default).</summary>
    public double Size { get; init; } = 400_000;

    /// <summary>Grid resolution (cells per side). Default 80 (5 km cells at the 400 km default — the resolution of the shipped real-world maps).</summary>
    public int Cells { get; init; } = 80;

    /// <summary>Elevation source: <c>api</c> (OpenTopoData SRTM) or <c>file</c> (a local grid).</summary>
    public string Source { get; init; } = "api";

    /// <summary>Grid file path (required when <see cref="Source"/> is <c>file</c>).</summary>
    public string? GridFile { get; init; }

    /// <summary>Output map JSON path. Default <c>data/maps/{name}.json</c> (kebab-cased name).</summary>
    public string? Out { get; init; }

    /// <summary>Preview SVG path. Default: the output path with a <c>.svg</c> extension.</summary>
    public string? Preview { get; init; }

    /// <summary>The combat era this map is sized for. Default <see cref="Era.Modern"/>.</summary>
    public Era Era { get; init; } = Era.Modern;
}

/// <summary>Parses the map generator's command-line arguments.</summary>
public static class MapGenCli
{
    /// <summary>The usage text (printed for <c>--help</c> and on a parse error).</summary>
    public const string Help = """
        AirCombat map generator — build a data/maps/*.json map (with real elevation) from a location.

        Usage:
          mapgen --name <name> --lat <deg> --lon <deg> [options]

        Required:
          --name <text>        Map display name.
          --lat <degrees>      Latitude of the map's south-west corner (the local (0,0) point).
          --lon <degrees>      Longitude of the map's south-west corner.

        Options:
          --size <meters>      Map size, square (default 400000 = the modern 400x400 km box).
          --cells <n>          Elevation grid resolution, cells per side (default 80).
          --alt <meters>       Origin altitude of the local Z=0 plane (default 0).
          --era <era>          Combat era: WorldWarTwo | ColdWar | Modern (default Modern).
          --source <api|file>  Elevation source (default api = OpenTopoData SRTM 90m).
          --grid-file <path>   For --source file: a CSV or JSON [[...],[...]] elevation grid.
          --out <path>         Output map JSON (default data/maps/{name}.json).
          --preview <path>     Preview SVG (default: the output path with a .svg extension).
          --help, -h           Show this help.

        Examples:
          mapgen --name "Samos Strait" --lat 37.46982 --lon 26.67243 --size 40000 --cells 40
          mapgen --name "My Coast" --lat 37.5 --lon 26.7 --source file --grid-file grid.csv --out data/maps/my-coast.json
        """;

    /// <summary>
    /// Parse the arguments into <see cref="MapGenOptions"/>. Returns the options and null on
    /// success, or null and an error message on failure (including <c>--help</c>, whose
    /// "error" is the usage text to print).
    /// </summary>
    public static (MapGenOptions? Options, string? Error) Parse(string[] args)
    {
        string? name = null;
        double? lat = null, lon = null;
        var alt = 0.0;
        var size = 400_000.0;
        var cells = 80;
        var source = "api";
        string? gridFile = null, outPath = null, preview = null;
        var era = Era.Modern;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h":
                    return (null, Help);

                case "--name":
                    name = Next(args, ref i, "--name");
                    if (name is null) return (null, name);
                    break;

                case "--lat":
                    if (!TryDouble(Next(args, ref i, "--lat"), out var latV, "latitude", -90, 90))
                        return (null, "latitude must be a number within ±90°.");
                    lat = latV;
                    break;

                case "--lon":
                    if (!TryDouble(Next(args, ref i, "--lon"), out var lonV, "longitude", -180, 180))
                        return (null, "longitude must be a number within ±180°.");
                    lon = lonV;
                    break;

                case "--alt":
                    if (!TryDouble(Next(args, ref i, "--alt"), out alt, "altitude", -450, 9000))
                        return (null, "altitude must be a number within -450..9000 m.");
                    break;

                case "--size":
                    if (!TryDouble(Next(args, ref i, "--size"), out size, "size", 1_000, 1_000_000))
                        return (null, "size must be a number of meters (1000..1000000).");
                    break;

                case "--cells":
                    var v = Next(args, ref i, "--cells");
                    if (v is null) return (null, v);
                    if (!int.TryParse(v, out cells) || cells < 2 || cells > 512)
                        return (null, $"--cells expects an integer 2..512, got '{v}'.");
                    break;

                case "--era":
                    var ev = Next(args, ref i, "--era");
                    if (ev is null) return (null, ev);
                    if (!Enum.TryParse(ev, ignoreCase: true, out era))
                        return (null, $"--era expects WorldWarTwo, ColdWar, or Modern, got '{ev}'.");
                    break;

                case "--source":
                    var sv = Next(args, ref i, "--source");
                    if (sv is null) return (null, sv);
                    source = sv.ToLowerInvariant();
                    if (source is not ("api" or "file" or "opentopodata" or "srtm"))
                        return (null, $"--source expects 'api' or 'file', got '{sv}'.");
                    break;

                case "--grid-file":
                    gridFile = Next(args, ref i, "--grid-file");
                    if (gridFile is null) return (null, gridFile);
                    break;

                case "--out":
                    outPath = Next(args, ref i, "--out");
                    if (outPath is null) return (null, outPath);
                    break;

                case "--preview":
                    preview = Next(args, ref i, "--preview");
                    if (preview is null) return (null, preview);
                    break;

                default:
                    return (null, $"Unknown argument '{args[i]}'. See --help.");
            }
        }

        if (name is null) return (null, "Missing required --name <text>. See --help.");
        if (lat is null || lon is null)
            return (null, "Missing required --lat <deg> and --lon <deg>. See --help.");
        if (source is "file" && gridFile is null)
            return (null, "--source file requires --grid-file <path>.");

        return (new MapGenOptions
        {
            Name = name,
            Lat = lat.Value,
            Lon = lon.Value,
            Alt = alt,
            Size = size,
            Cells = cells,
            Source = source,
            GridFile = gridFile,
            Out = outPath,
            Preview = preview,
            Era = era,
        }, null);
    }

    /// <summary>Read the value following <paramref name="flag"/>, or return an error string.</summary>
    private static string? Next(string[] args, ref int i, string flag)
    {
        if (i + 1 >= args.Length)
            return $"{flag} expects a value.";
        return args[++i];
    }

    /// <summary>Parse a numeric argument, checking it is a number within [min, max].</summary>
    private static bool TryDouble(string? raw, out double value, string what, double min, double max)
    {
        value = 0;
        if (raw is null) return false;
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value))
            return false;
        return value >= min && value <= max;
    }
}

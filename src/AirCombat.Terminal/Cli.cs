namespace AirCombat.Terminal;

/// <summary>The parsed command-line options for the terminal app.</summary>
public sealed record CliOptions
{
    /// <summary>Play out the battle headless and print a summary (no keyboard/console).</summary>
    public bool NonInteractive { get; init; }

    /// <summary>Cap on the number of ticks in non-interactive mode; null = run to completion.</summary>
    public int? MaxTicks { get; init; }

    /// <summary>The battle seed (determinism).</summary>
    public int Seed { get; init; } = Cli.DefaultSeed;

    /// <summary>Optional TacView (ACMI) export file path; null = no export.</summary>
    public string? TacviewFile { get; init; }

    /// <summary>Optional map file (a <c>--map</c> path or bare name); null = the scenario's map.</summary>
    public string? MapPath { get; init; }

    /// <summary>The scenario to run (<c>skirmish</c> or <c>modern</c>).</summary>
    public string ScenarioName { get; init; } = Cli.DefaultScenario;

    /// <summary>
    /// Area scale factor for the <c>modern</c> scenario (×1 = the 40×40 km era default;
    /// ×10 = a 400×400 km box). Unit placements scale with it. Ignored by <c>skirmish</c>.
    /// </summary>
    public double Scale { get; init; } = 1.0;
}

/// <summary>
/// Parses the terminal app's command-line arguments. Extracted from <c>Main</c> so the
/// parsing (and its error handling) is unit-testable without launching the console app.
/// </summary>
public static class Cli
{
    /// <summary>The default battle seed.</summary>
    public const int DefaultSeed = 20_261_116;

    /// <summary>The default scenario name.</summary>
    public const string DefaultScenario = "skirmish";

    /// <summary>
    /// Parse the arguments. On success returns the options with a null error; on failure
    /// (a flag missing its value, a non-integer where one is expected, or an unknown flag)
    /// returns null options and a human-readable error message.
    /// </summary>
    public static (CliOptions? Options, string? Error) Parse(string[] args)
    {
        var nonInteractive = false;
        int? maxTicks = null;
        var seed = DefaultSeed;
        string? tacviewFile = null;
        string? mapPath = null;
        var scenarioName = DefaultScenario;
        var scale = 1.0;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--non-interactive":
                    nonInteractive = true;
                    break;
                case "--ticks":
                    if (i + 1 >= args.Length) return (null, "--ticks expects a value");
                    var ticksArg = args[++i];
                    if (!int.TryParse(ticksArg, out var ticksValue))
                        return (null, $"--ticks expects an integer, got '{ticksArg}'");
                    maxTicks = ticksValue;
                    break;
                case "--seed":
                    if (i + 1 >= args.Length) return (null, "--seed expects a value");
                    var seedArg = args[++i];
                    if (!int.TryParse(seedArg, out var seedValue))
                        return (null, $"--seed expects an integer, got '{seedArg}'");
                    seed = seedValue;
                    break;
                case "--tacview":
                    if (i + 1 >= args.Length) return (null, "--tacview expects a file path");
                    tacviewFile = args[++i];
                    break;
                case "--map":
                    if (i + 1 >= args.Length) return (null, "--map expects a file path");
                    mapPath = args[++i];
                    break;
                case "--scenario":
                    if (i + 1 >= args.Length) return (null, "--scenario expects a value");
                    scenarioName = args[++i];
                    break;
                case "--scale":
                    if (i + 1 >= args.Length) return (null, "--scale expects a value");
                    var scaleArg = args[++i];
                    if (!double.TryParse(scaleArg, out var scaleValue) || scaleValue <= 0)
                        return (null, $"--scale expects a positive number, got '{scaleArg}'");
                    scale = scaleValue;
                    break;
                default:
                    return (null, $"unknown argument '{args[i]}'");
            }
        }

        return (new CliOptions
        {
            NonInteractive = nonInteractive,
            MaxTicks = maxTicks,
            Seed = seed,
            TacviewFile = tacviewFile,
            MapPath = mapPath,
            ScenarioName = scenarioName,
            Scale = scale,
        }, null);
    }
}

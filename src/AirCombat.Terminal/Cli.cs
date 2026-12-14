using System.Globalization;
using AirCombat.Core.Validation;

namespace AirCombat.Terminal;

/// <summary>The parsed command-line options for the terminal app.</summary>
public sealed record CliOptions
{
    /// <summary>
    /// Print the version and exit (<c>--version</c>, E4): a pure-information flag -
    /// <c>Program.Main</c> short-circuits on it before any battle logic, so it combines
    /// with any other flag without changing the run.
    /// </summary>
    public bool ShowVersion { get; init; }

    /// <summary>Play out the battle headless and print a summary (no keyboard/console).</summary>
    public bool NonInteractive { get; init; }

    /// <summary>
    /// Run the validation matrix (T3.5) instead of a battle: each canonical engagement
    /// over <see cref="Seeds"/> seeds, the aggregate compared to its bands, a report per
    /// engagement, and a non-zero exit code if any band is violated.
    /// </summary>
    public bool Validate { get; init; }

    /// <summary>The seed count for <c>--validate</c> (default 100, the documented baseline).</summary>
    public int Seeds { get; init; } = ValidationMatrix.DefaultSeeds;

    /// <summary>Cap on the number of ticks in non-interactive mode; null = run to completion.</summary>
    public int? MaxTicks { get; init; }

    /// <summary>The battle seed (determinism).</summary>
    public int Seed { get; init; } = Cli.DefaultSeed;

    /// <summary>Optional TacView (ACMI) export file path; null = no export.</summary>
    public string? TacviewFile { get; init; }

    /// <summary>
    /// Optional lock-loss diagnostic CSV path; null = no export. When set, the battle's
    /// midcourse datalink lock losses (the cause factors for each pitbull transition) are
    /// written to this file after the battle.
    /// </summary>
    public string? LockLossFile { get; init; }

    /// <summary>
    /// Optional event-log CSV path; null = no export. When set, the battle's full event
    /// stream (launches, hits, expiries, kills, radio calls, ...) is written to this file
    /// after the battle, for outcome analysis.
    /// </summary>
    public string? EventsFile { get; init; }

    /// <summary>
    /// Optional endgame-instrumentation CSV path (F0); null = no export. When set, the
    /// battle's per-shot endgame records (closest approach, target peak G, aspect, closing
    /// speed, LOS rate, the Pk the fuze roll was tested against, pitbull) are written to
    /// this file after the battle - the per-shot evidence the endgame report aggregates.
    /// </summary>
    public string? EndgameFile { get; init; }

    /// <summary>Optional map file (a <c>--map</c> path or bare name); null = the scenario's map.</summary>
    public string? MapPath { get; init; }

    /// <summary>
    /// The scenario to run (<c>skirmish</c>, <c>modern</c>, <c>wwii</c>, or
    /// <c>coldwar</c>).
    /// </summary>
    public string ScenarioName { get; init; } = Cli.DefaultScenario;

    /// <summary>
    /// Area scale factor for the multi-type era scenarios (<c>modern</c>, <c>wwii</c>,
    /// <c>coldwar</c>; x1 = the era's default box, x10 = ten times that). Unit placements
    /// scale with it. Ignored by <c>skirmish</c>.
    /// </summary>
    public double Scale { get; init; } = 1.0;

    /// <summary>
    /// Base launch aggressiveness for the battle's pilots (0..1): the fraction of a
    /// missile's launch range at which a pilot fires. 1.0 = fire as soon as the target is
    /// in envelope; a lower value (e.g. 0.9) makes pilots wait until the target is closer
    /// before firing, trading reach for a better shot. Each pilot is derived from this base
    /// with a small per-pilot spread (leaders more aggressive than wingmen).
    /// </summary>
    public double LaunchPct { get; init; } = 1.0;

    /// <summary>
    /// Base sensor-range gate for the battle's pilots (0..1): the fraction of a pilot's
    /// own (weather-adjusted) radar range within which a long-range (radar-guided) missile
    /// may be launched. Null = the scenario's default (0.95); 1.0 = no gate; a lower
    /// value makes pilots wait until the contact is within that fraction of their radar
    /// range before firing a radar-guided missile. IR missiles are unaffected. Each pilot
    /// is derived from this base with a small per-pilot spread (leaders more aggressive
    /// than wingmen).
    /// </summary>
    public double? SensorPct { get; init; }

    /// <summary>
    /// Optional weather preset name (<c>clear</c>, <c>overcast</c>, <c>storm</c>, the
    /// time-varying <c>clear-varying</c> / <c>overcast-varying</c> / <c>storm-varying</c>,
    /// or the spatial <c>front</c> / <c>shear</c>); null = keep the scenario's default
    /// weather (clear).
    /// </summary>
    public string? WeatherName { get; init; }

    /// <summary>
    /// Optional replay file (C6) to record after a headless battle: the seed + input
    /// log that rebuilds it, plus the outcome fingerprint. Requires
    /// <see cref="NonInteractive"/> (an interactive session's keyboard input is not
    /// replayable from a file); null = no recording.
    /// </summary>
    public string? RecordFile { get; init; }

    /// <summary>
    /// Optional replay file (C6) to replay: rebuild the battle from the file's recorded
    /// inputs, re-run it, and verify the battle reproduced byte-for-byte (the
    /// recomputed fingerprint equals the recorded one). Always runs headless; the
    /// battle-shaping flags are ignored - the file's inputs govern; null = no replay.
    /// </summary>
    public string? ReplayFile { get; init; }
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
        var showVersion = false;
        var nonInteractive = false;
        var validate = false;
        var seeds = ValidationMatrix.DefaultSeeds;
        int? maxTicks = null;
        var seed = DefaultSeed;
        string? tacviewFile = null;
        string? lockLossFile = null;
        string? eventsFile = null;
        string? endgameFile = null;
        string? mapPath = null;
        var scenarioName = DefaultScenario;
        var scale = 1.0;
        var launchPct = 1.0;
        double? sensorPct = null;
        string? weatherName = null;
        string? recordFile = null;
        string? replayFile = null;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version":
                    showVersion = true;
                    break;
                case "--non-interactive":
                    nonInteractive = true;
                    break;
                case "--validate":
                    validate = true;
                    break;
                case "--seeds":
                    if (i + 1 >= args.Length) return (null, "--seeds expects a value");
                    var seedsArg = args[++i];
                    if (!int.TryParse(seedsArg, out var seedsValue) || seedsValue < 1)
                        return (null, $"--seeds expects a positive integer, got '{seedsArg}'");
                    seeds = seedsValue;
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
                case "--lockloss":
                    if (i + 1 >= args.Length) return (null, "--lockloss expects a file path");
                    lockLossFile = args[++i];
                    break;
                case "--events":
                    if (i + 1 >= args.Length) return (null, "--events expects a file path");
                    eventsFile = args[++i];
                    break;
                case "--endgame":
                    if (i + 1 >= args.Length) return (null, "--endgame expects a file path");
                    endgameFile = args[++i];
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
                    // T3.4(f): invariant culture - "--scale 0.5" must parse on a comma-decimal machine too.
                    if (!double.TryParse(scaleArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var scaleValue) || scaleValue <= 0)
                        return (null, $"--scale expects a positive number, got '{scaleArg}'");
                    scale = scaleValue;
                    break;
                case "--launch-pct":
                    if (i + 1 >= args.Length) return (null, "--launch-pct expects a value");
                    var launchPctArg = args[++i];
                    if (!double.TryParse(launchPctArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var launchPctValue) || launchPctValue <= 0 || launchPctValue > 1)
                        return (null, $"--launch-pct expects a number in (0,1], got '{launchPctArg}'");
                    launchPct = launchPctValue;
                    break;
                case "--sensor-pct":
                    if (i + 1 >= args.Length) return (null, "--sensor-pct expects a value");
                    var sensorPctArg = args[++i];
                    if (!double.TryParse(sensorPctArg, NumberStyles.Float, CultureInfo.InvariantCulture, out var sensorPctValue) || sensorPctValue <= 0 || sensorPctValue > 1)
                        return (null, $"--sensor-pct expects a number in (0,1], got '{sensorPctArg}'");
                    sensorPct = sensorPctValue;
                    break;
                case "--weather":
                    if (i + 1 >= args.Length) return (null, "--weather expects a value");
                    weatherName = args[++i];
                    break;
                case "--record":
                    if (i + 1 >= args.Length) return (null, "--record expects a file path");
                    recordFile = args[++i];
                    break;
                case "--replay":
                    if (i + 1 >= args.Length) return (null, "--replay expects a file path");
                    replayFile = args[++i];
                    break;
                default:
                    return (null, $"unknown argument '{args[i]}'");
            }
        }

        return (new CliOptions
        {
            ShowVersion = showVersion,
            NonInteractive = nonInteractive,
            Validate = validate,
            Seeds = seeds,
            MaxTicks = maxTicks,
            Seed = seed,
            TacviewFile = tacviewFile,
            LockLossFile = lockLossFile,
            EventsFile = eventsFile,
            EndgameFile = endgameFile,
            MapPath = mapPath,
            ScenarioName = scenarioName,
            Scale = scale,
            LaunchPct = launchPct,
            SensorPct = sensorPct,
            WeatherName = weatherName,
            RecordFile = recordFile,
            ReplayFile = replayFile,
        }, null);
    }
}

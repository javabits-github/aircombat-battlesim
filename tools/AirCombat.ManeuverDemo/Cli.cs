namespace AirCombat.ManeuverDemo;

/// <summary>
/// The demo tool's command line: <c>--airframe</c>, <c>--acmi</c>, <c>--no-acmi</c>,
/// <c>--help</c>. A developer tool - no config files, no profiles.
/// </summary>
internal sealed record CliOptions(
    string Airframe,
    string AcmiPath,
    bool NoAcmi);

internal static class Cli
{
    /// <summary>The usage text - printed for <c>--help</c> (exit 0) and on a parse error,
    /// the MapGen CLI's convention: the "error" for <c>--help</c> *is* the usage.</summary>
    public const string Help = """
        AirCombat Maneuver Demo - fly every combat maneuver through the pure BFM harness.

        Usage: dotnet run --project tools/AirCombat.ManeuverDemo -- [options]

        Options:
          --airframe <name>   the roster airframe to fly (data/aircraft/<name>.json;
                              default: f16)
          --acmi <path>       write the TacView ACMI export here
                              (default: maneuver-gallery.acmi)
          --no-acmi           skip the ACMI export (console gallery only)
          -h, --help          show this help

        The gallery is deterministic: no RNG anywhere - the same airframe and catalog
        always produce the same report and a byte-identical ACMI.
        """;

    /// <summary>Parse <paramref name="args"/>; returns (options, error) - a non-null error
    /// with a null options means the run cannot start.</summary>
    public static (CliOptions? Options, string? Error) Parse(string[] args)
    {
        var airframe = "f16";
        var acmiPath = "maneuver-gallery.acmi";
        var noAcmi = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--airframe":
                    if (i + 1 >= args.Length) return (null, "--airframe needs a value");
                    airframe = args[++i];
                    break;
                case "--acmi":
                    if (i + 1 >= args.Length) return (null, "--acmi needs a value");
                    acmiPath = args[++i];
                    break;
                case "--no-acmi":
                    noAcmi = true;
                    break;
                case "-h":
                case "--help":
                    return (null, Help);
                default:
                    return (null, $"unknown option '{args[i]}'\n\n{Help}");
            }
        }

        return (new CliOptions(airframe, acmiPath, noAcmi), null);
    }
}
using System.Reflection;

namespace AirCombat.Core;

/// <summary>
/// Build metadata surfaced by the front-ends (E4 - the plan's versioning unit): the
/// single repo-wide version from <c>Directory.Build.props</c>'s <c>&lt;Version&gt;</c>,
/// read from the assembly's informational version at runtime. One source - the terminal's
/// <c>--version</c> and the web HUD both read this, so no front-end hard-codes a version
/// string that can drift from the build.
/// </summary>
public static class BuildInfo
{
    /// <summary>
    /// The repo-wide version (e.g. <c>"0.1.0"</c>), or <c>"dev"</c> when the build
    /// stamped none. A source-revision suffix (<c>+&lt;sha&gt;</c>, added by SourceLink
    /// when <c>SourceRevisionId</c> is set - not here) is stripped: the surfaced version
    /// is the semantic version.
    /// </summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var attribute = typeof(BuildInfo).Assembly
            .GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), inherit: false)
            .FirstOrDefault() as AssemblyInformationalVersionAttribute;
        var version = attribute?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version)) return "dev";
        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}
using AirCombat.Core.Air;

namespace AirCombat.Core.Tests;

/// <summary>
/// Shared test data: locates the repo's <c>data/aircraft</c> directory and loads the
/// Fencer model (the skirmish default and the physics-test fixture) from
/// <c>fencer.json</c>. The core library is location-agnostic and never resolves
/// <c>data/</c> paths itself, so the tests do — this is the one place they do it,
/// instead of each test file duplicating the directory walk.
/// </summary>
public static class TestData
{
    private static AircraftModel? _fencer;

    /// <summary>
    /// Locate the repo's <c>data/aircraft</c> directory by walking up from the test
    /// output directory. Robust to the build configuration (Debug/Release) and to the
    /// output depth, unlike a hardcoded relative path.
    /// </summary>
    public static string AircraftDataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = new DirectoryInfo(Path.Combine(dir.FullName, "data", "aircraft"));
            if (candidate.Exists) return candidate.FullName;
        }
        throw new DirectoryNotFoundException($"Could not locate data/aircraft from {AppContext.BaseDirectory}");
    }

    /// <summary>The Fencer model from <c>data/aircraft/fencer.json</c> (loaded once, cached).</summary>
    public static AircraftModel Fencer() =>
        _fencer ??= AircraftModelLoader.Load(Path.Combine(AircraftDataDir(), "fencer.json"));

    /// <summary>
    /// Locate the repo's <c>data/missiles</c> directory by walking up from the test
    /// output directory (same walk as <see cref="AircraftDataDir"/>).
    /// </summary>
    public static string MissilesDataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = new DirectoryInfo(Path.Combine(dir.FullName, "data", "missiles"));
            if (candidate.Exists) return candidate.FullName;
        }
        throw new DirectoryNotFoundException($"Could not locate data/missiles from {AppContext.BaseDirectory}");
    }
}

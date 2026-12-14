using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Shared test data: locates the repo's <c>data/aircraft</c> directory and loads the
/// Fencer model (the skirmish default and the physics-test fixture) from
/// <c>fencer.json</c>. The core library is location-agnostic and never resolves
/// <c>data/</c> paths itself, so the tests do - this is the one place they do it,
/// instead of each test file duplicating the directory walk.
/// </summary>
public static class TestData
{
    private static AircraftModel? _fencer;
    private static AircraftModel? _spitfire;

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
    /// The Spitfire Mk IX from <c>data/aircraft/spitfire.json</c> (loaded once, cached) -
    /// the shipped WWII-prop fixture for the propeller-branch physics tests (T4.2a).
    /// </summary>
    public static AircraftModel Spitfire() =>
        _spitfire ??= AircraftModelLoader.Load(Path.Combine(AircraftDataDir(), "spitfire.json"));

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

    private static MissileCatalog? _missileCatalog;

    /// <summary>
    /// The full missile catalog from <c>data/missiles</c> (loaded once, cached). This is
    /// the catalog the terminal app uses, so battles built with it fight with the
    /// airframes' real named missiles (AIM-120D, Meteor, ...) instead of the four built-in
    /// generics. The cache matters: <see cref="Loadout.Count"/> compares missile types by
    /// reference, so a test must assert against the same instance the sim was built with.
    /// </summary>
    public static MissileCatalog MissileCatalog() =>
        _missileCatalog ??= MissileTypeLoader.LoadDirectory(MissilesDataDir());

    /// <summary>
    /// Locate the repo's <c>data/maps</c> directory by walking up from the test output
    /// directory (same walk as <see cref="AircraftDataDir"/>).
    /// </summary>
    public static string MapsDataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = new DirectoryInfo(Path.Combine(dir.FullName, "data", "maps"));
            if (candidate.Exists) return candidate.FullName;
        }
        throw new DirectoryNotFoundException($"Could not locate data/maps from {AppContext.BaseDirectory}");
    }

    private static readonly Dictionary<string, BattleArea> Maps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Load the named map from <c>data/maps</c> (cached) - the resolver for an
    /// engagement's <see cref="AirCombat.Core.Validation.CanonicalEngagement.Map"/> field
    /// (I2: the naval leg runs on the english-channel map). The cache keeps repeated
    /// matrix seeds from re-reading the same file (and the same <see cref="BattleArea"/>
    /// instance across the seeds of one run).
    /// </summary>
    public static BattleArea Map(string name)
    {
        if (Maps.TryGetValue(name, out var area)) return area;
        return Maps[name] = AirCombat.Core.MapLoader.Load(Path.Combine(MapsDataDir(), name + ".json"));
    }

    /// <summary>
    /// The map-loader function the validation harness threads to the engagements
    /// (<see cref="AirCombat.Core.Validation.ValidationMatrix.Run"/>'s <c>mapLoader</c>):
    /// a bare map name -> the loaded <see cref="BattleArea"/>. Core is location-agnostic -
    /// the engagement names its map, the caller resolves it.
    /// </summary>
    public static Func<string, BattleArea> MapLoader() => Map;
}

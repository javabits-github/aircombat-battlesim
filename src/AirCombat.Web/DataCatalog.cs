using System.Reflection;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Web;

/// <summary>
/// The data-driven aircraft and missile definitions for the web front-end. A browser has no
/// filesystem, so the same JSON the terminal reads from <c>data/</c> ships inside this
/// assembly as embedded resources and is parsed from strings via the Core loaders'
/// <c>LoadJson</c> methods (no Core change needed). The result is the roster of airframes
/// (keyed by name) and the missile catalog that the scenarios resolve their weapons against.
/// </summary>
public sealed class DataCatalog
{
    /// <summary>The embedded-resource name prefix (see the csproj <c>LogicalName</c>).</summary>
    private const string Prefix = "AirCombat.Web.Data.";

    /// <summary>Every airframe, keyed by its display name (e.g. "Fencer", "F-22 Raptor").</summary>
    public IReadOnlyDictionary<string, AircraftModel> Aircraft { get; }

    /// <summary>The missile catalog (the data-driven weapons).</summary>
    public MissileCatalog Missiles { get; }

    /// <summary>
    /// The loadable maps, keyed by display name (e.g. "Hills", "Samos Strait"). Each carries
    /// its own terrain (a heightmap) and geographic origin, so a battle can run over real
    /// ground. The era-default flat map is not listed here — it is the "default" choice.
    /// </summary>
    public IReadOnlyDictionary<string, BattleArea> Maps { get; }

    public DataCatalog()
    {
        var asm = typeof(DataCatalog).Assembly;
        var aircraft = new Dictionary<string, AircraftModel>();
        var missiles = new List<MissileType>();
        var maps = new Dictionary<string, BattleArea>();

        foreach (var name in asm.GetManifestResourceNames())
        {
            if (!name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            using var stream = asm.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Embedded resource '{name}' not found.");
            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();

            // The logical name is "AirCombat.Web.Data.<kind>.<file>.json"; the kind segment
            // tells us which loader to use.
            var kind = name[Prefix.Length..].Split('.')[0];
            switch (kind)
            {
                case "aircraft":
                    var model = AircraftModelLoader.LoadJson(json);
                    aircraft[model.Name] = model;
                    break;
                case "missiles":
                    missiles.Add(MissileTypeLoader.LoadJson(json));
                    break;
                case "maps":
                    var area = MapLoader.LoadJson(json);
                    maps[area.Name] = area;
                    break;
            }
        }

        Aircraft = aircraft;
        Missiles = new MissileCatalog(missiles);
        Maps = maps;
    }
}

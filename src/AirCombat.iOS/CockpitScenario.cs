using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Foundation;

namespace AirCombat.iOS;

/// <summary>
/// Builds the iOS cockpit's battle (M2): the same modern roster scenario the Windows cockpit
/// fields (<c>AirCombat.Windows/CockpitScenario.cs</c> is the reference - adopted, not
/// re-derived): the 400x400 km Blue/Red battle with the picked airframe fielded as an extra
/// Blue squadron behind the default line, over a real map.
///
/// <para>One platform swap against the Windows build: <b>data discovery</b>. Windows walks up
/// from the exe directory for the repo's <c>data/</c> tree; iOS ships the same JSON as
/// BundleResources inside the app bundle (the csproj's <c>Link</c> paths put them under
/// <c>data/</c>), discovered here through <see cref="NSBundle"/> - the no-asset-pipeline
/// convention's bundle form.</para>
/// </summary>
internal static class CockpitScenario
{
    /// <summary>The scenario label the cockpit runs (for the HUD's status line).</summary>
    public const string ScenarioName = "Modern (iOS)";

    /// <summary>
    /// The map the cockpit's battle flies over (<c>data/maps/&lt;name&gt;.json</c>):
    /// venice-lagoon - the same pick as the Windows cockpit (the showcase map with real
    /// relief; the era battle's placements scale 1:1 onto its 400x400 km box).
    /// </summary>
    public const string MapName = "venice-lagoon";

    /// <summary>The built battle: the simulation, the player's jet (the squadron's leader),
    /// and the roster the picker cycles (every airframe in <c>data/aircraft</c>).</summary>
    public sealed record Result(BattleSimulation Sim, Aircraft PlayerJet, Squadron PlayerSquadron, IReadOnlyList<string> Roster);

    /// <summary>
    /// The picker's list: every airframe name in <c>data/aircraft</c>, sorted (the deterministic
    /// order the menu cycles). Loaded once at startup - the data ships in the app bundle.
    /// </summary>
    public static IReadOnlyList<string> LoadRoster()
    {
        var roster = AircraftModelLoader.LoadDirectory(LocateDataSubDir("aircraft"));
        var names = roster.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray();
        return names;
    }

    /// <summary>
    /// Builds the battle for the picked <paramref name="airframeName"/> at <paramref name="seed"/>:
    /// the modern roster battle plus the player's squadron (two jets of the picked type; the
    /// leader is the jet the cockpit takes controls of). Deterministic for a given (airframe,
    /// seed) - the same pair always fields the same battle, the same way the Windows cockpit's
    /// build does.
    /// </summary>
    public static Result Build(string airframeName, int seed)
    {
        var roster = AircraftModelLoader.LoadDirectory(LocateDataSubDir("aircraft"));
        if (!roster.TryGetValue(airframeName, out var model))
        {
            throw new ArgumentException($"the roster has no airframe '{airframeName}'", nameof(airframeName));
        }

        // The map override - the same call the Windows cockpit's build rides (Scenario.WithArea
        // scales the placements proportionally to the map's size, so the battle keeps its
        // geometry on any map; venice-lagoon is the era box's own size, so it scales 1:1).
        // The catalog rides along (WithArea copies it through), so the named missiles still
        // resolve.
        var area = MapLoader.Load(Path.Combine(LocateDataSubDir("maps"), MapName + ".json"));
        var scenario = Scenarios.ModernBattle(roster, seed)
            .WithMissileCatalog(MissileTypeLoader.LoadDirectory(LocateDataSubDir("missiles")))
            .WithArea(area);

        // The player's squadron: the era battle's own placement geometry, one slot behind the
        // default six Blue squadrons, so the jet exists whichever type the picker chose.
        // The placement scales to the loaded map the same way WithArea scaled the twelve
        // (the era battle's 40 km design box -> the map's size, x and y separately).
        var sx = area.Width / 40_000.0;
        var sy = area.Depth / 40_000.0;
        var center = new Vec3(area.Width / 2, area.Depth / 2, 9_000);
        var slot = 6;
        var squadronName = $"{ShortName(airframeName)} Player";
        scenario.Squadrons.Add(new SquadronSpec
        {
            Name = squadronName,
            Faction = Faction.Blue,
            Model = model,
            // No explicit loadout: the jet carries its airframe's default weapons - the same
            // realistic load every other fielded type fields.
            Start = new Vec3((5_000 + slot * 1_500) * sx, (5_000 + slot * 1_500) * sy, 8_000 + (slot % 2) * 2_000),
            Order = new SquadronOrder { Kind = OrderKind.Engage, Point = center },
            Skill = 0.55,
            Count = 2,
        });

        var sim = scenario.Build();
        var squadron = sim.Squadrons.First(s => s.Name == squadronName);
        return new Result(sim, squadron.Members[0], squadron, roster.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// The squadron's short name from the airframe name - the era battle's own derivation
    /// ("F-35C Lightning II" -> "F-35C"; a two-token maker prefix like "Bf 109" takes both).
    /// </summary>
    private static string ShortName(string airframeName)
    {
        var tokens = airframeName.Split(' ');
        return tokens.Length > 1 && tokens[0].Length <= 2
            ? $"{tokens[0]} {tokens[1]}"
            : tokens[0];
    }

    /// <summary>
    /// Locates a <c>data/&lt;subDir&gt;</c> directory inside the app bundle: the BundleResource
    /// items ship the repo's <c>data/</c> tree under <c>data/</c> in the bundle (the csproj's
    /// forward-slash Link paths). The resource root is tried first, then the bundle root -
    /// on iOS both name the same directory (the .app has no separate Resources folder), and
    /// the belt-and-braces covers the host quirk without a runtime probe.
    /// </summary>
    internal static string LocateDataSubDir(string subDir)
    {
        var bundle = NSBundle.MainBundle;
        foreach (var root in new[] { bundle.ResourcePath, bundle.BundlePath })
        {
            if (root is null)
            {
                continue;
            }

            var candidate = Path.Combine(root, "data", subDir);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException(
            $"data/{subDir} not found in the app bundle ({bundle.BundlePath})");
    }
}
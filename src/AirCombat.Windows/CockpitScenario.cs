using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Windows;

/// <summary>
/// Builds the cockpit's battle: the modern roster scenario (the 400x400 km Blue/Red battle,
/// <c>frontend-shared-core.md</c> / W1: "Modern scenario, seed picker, aircraft picker over
/// the roster, take controls on one jet") with the picker's airframe fielded as an extra Blue
/// squadron - so the full roster is flyable, not just the twelve types the default split
/// fields. The added squadron mirrors the era battle's own placement geometry (one slot behind
/// the default Blue line, Engage order on the battle center), so the player's jet starts with
/// its side and flies into the fight with the rest of Blue.
///
/// <para>The battle flies over a real map (<see cref="MapName"/>): the era battle's default
/// area is the flat prototype terrain - every cell at sea level - which reads as one uniform
/// sheet from the air (the 3D view's water rule paints h &lt;= 0 as water, and there is no
/// relief to see). A loaded heightmap gives the 3D view's terrain patch real character - the
/// plan's B6 checklist ("terrain character visible on a heightmap map") needs one.</para>
///
/// <para>Data discovery is the terminal's <c>LocateDataSubDir</c> pattern (the shared
/// conventions: the repo's <c>data/</c> tree ships beside the exe - no embedded resources, no
/// asset pipeline): the walk looks above the exe directory and the working directory.</para>
/// </summary>
internal static class CockpitScenario
{
    /// <summary>The scenario label the cockpit runs (for the HUD's status line).</summary>
    public const string ScenarioName = "Modern (cockpit)";

    /// <summary>
    /// The map the cockpit's battle flies over (<c>data/maps/&lt;name&gt;.json</c>):
    /// venice-lagoon - the plan's B5 showcase (lagoon water under the Alps' snow caps:
    /// 1,107 cells over the snow line, max 3,506 m) and the B6 checklist's heightmap.
    /// 400x400 km - the modern era box's own size - so the era battle's placements
    /// scale 1:1 onto it.
    /// </summary>
    public const string MapName = "venice-lagoon";

    /// <summary>The built battle: the simulation, the player's jet (the squadron's leader),
    /// and the roster the picker cycles (every airframe in <c>data/aircraft</c>).</summary>
    public sealed record Result(BattleSimulation Sim, Aircraft PlayerJet, Squadron PlayerSquadron, IReadOnlyList<string> Roster);

    /// <summary>
    /// The picker's list: every airframe name in <c>data/aircraft</c>, sorted (the deterministic
    /// order the menu cycles). Loaded once at startup - the data ships beside the exe.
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
    /// seed) - the same pair always fields the same battle, the same way the terminal's
    /// scenario selection does.
    /// </summary>
    public static Result Build(string airframeName, int seed)
    {
        var roster = AircraftModelLoader.LoadDirectory(LocateDataSubDir("aircraft"));
        if (!roster.TryGetValue(airframeName, out var model))
        {
            throw new ArgumentException($"the roster has no airframe '{airframeName}'", nameof(airframeName));
        }

        // The map override - the same call the terminal's --map rides (Scenario.WithArea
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
    /// Locates a <c>data/&lt;subDir&gt;</c> directory by walking up from the exe directory and
    /// the working directory (the terminal's discovery pattern - the data ships beside the exe).
    /// </summary>
    internal static string LocateDataSubDir(string subDir)
    {
        var roots = new[]
        {
            new DirectoryInfo(AppContext.BaseDirectory),
            new DirectoryInfo(Directory.GetCurrentDirectory()),
        };
        foreach (var root in roots)
        {
            for (var dir = root; dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "data", subDir);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        throw new DirectoryNotFoundException(
            $"data/{subDir} not found above {AppContext.BaseDirectory} or {Directory.GetCurrentDirectory()}");
    }
}

using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Validates that each era's battle box is sized to its weapons (T1.1). The binding
/// constraint is the missiles' launch range: missiles that leave the box are deleted, so
/// the longest missile an era can field must fit the box with margin (a launch from near
/// an edge must not exit the box). The modern box is additionally checked against the
/// longest radar picture (a radar bubble larger than the box is harmless — there are no
/// targets outside — but far larger signals a box sized for the wrong era; the cold-war
/// data's 80 km radars legitimately exceed its 60 km box, so the radar check is modern-only).
///
/// The airframes come from the era's built-in scenario (the same roster the battle fields)
/// and the weapons resolve from the data catalog, so the tests are fully data-driven: a new
/// airframe or missile that breaks the box sizing fails here.
/// </summary>
public class ScenarioValidationTests
{
    private static Scenario ScenarioFor(Era era, IReadOnlyDictionary<string, AircraftModel> roster) => era switch
    {
        Era.Modern => Scenarios.ModernBattle(roster),
        Era.ColdWar => Scenarios.ColdWar(roster),
        _ => Scenarios.WWII(roster),
    };

    /// <summary>The longest launch range (meters) among the era's deployed airframes' default loads.</summary>
    private static double MaxLaunchRange(IReadOnlyList<AircraftModel> deployed, MissileCatalog catalog) => deployed
        .SelectMany(m => m.CreateLoadout(catalog).Missiles)
        .Select(ml => ml.Type.LaunchRange)
        .DefaultIfEmpty(0)
        .Max();

    [Fact]
    public void Modern_Map_Fits_Its_Weapons()
    {
        var (w, d) = BattleArea.SizeForEra(Era.Modern);
        var catalog = MissileTypeLoader.LoadDirectory(TestData.MissilesDataDir());
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var deployed = Scenarios.ModernBattle(roster).Squadrons
            .Select(s => s.Model).Distinct().ToList();
        Assert.NotEmpty(deployed); // the roster loaded (a missing data dir would fail above)

        // The longest missile the battle can field must fit the box with margin: a missile
        // launched near an edge must not leave the box (missiles that leave are deleted).
        var maxLaunch = MaxLaunchRange(deployed, catalog);
        Assert.True(maxLaunch <= w * 0.6,
            $"modern: longest launch range {maxLaunch / 1000:0.#} km exceeds 0.6× the {w / 1000:0} km box");

        // The longest radar picture must fit the box.
        var maxRadar = deployed.Max(m => m.RadarRange);
        Assert.True(maxRadar <= w,
            $"modern: longest radar {maxRadar / 1000:0.#} km exceeds the {w / 1000:0} km box");
    }

    [Theory]
    [InlineData(Era.Modern)]
    [InlineData(Era.ColdWar)]
    [InlineData(Era.WorldWarTwo)]
    public void Era_Box_Fits_Its_Missiles(Era era)
    {
        var (w, d) = BattleArea.SizeForEra(era);
        var catalog = MissileTypeLoader.LoadDirectory(TestData.MissilesDataDir());
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var deployed = ScenarioFor(era, roster).Squadrons
            .Select(s => s.Model).Distinct().ToList();
        Assert.NotEmpty(deployed);

        var maxLaunch = MaxLaunchRange(deployed, catalog);
        Assert.True(maxLaunch <= w * 0.6,
            $"{era}: longest launch range {maxLaunch / 1000:0.#} km exceeds 0.6× the {w / 1000:0} km box");
    }
}

using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the JSON data loaders (<see cref="AircraftModelLoader"/> and
/// <see cref="MapLoader"/>). These pin the data-driven contract: new aircraft and maps
/// are added as JSON, not code. The tests verify that (a) a JSON string round-trips into
/// a well-formed model/area, and (b) every aircraft data file that ships with the repo
/// actually loads and carries plausible values — so a malformed file or a schema drift
/// (a renamed/added field) is caught here rather than surfacing as a silent zero in a
/// full battle.
/// </summary>
public class JsonLoadingTests
{
    // --- AircraftModelLoader: string round-trip ---------------------------------

    [Fact]
    public void LoadJson_Parses_All_Fields()
    {
        const string json = """
        {
          "name": "Fencer", "mass": 9500, "wingArea": 42, "cd0": 0.02, "kInduced": 0.10,
          "maxThrust": 115000, "militaryThrust": 70000, "maxG": 8, "maxSpeed": 590,
          "stallSpeed": 130, "fuelCapacity": 3200, "fuelBurn": 0.85, "fuelReserve": 400,
          "maxAltitude": 16000, "radarRange": 45000, "visualRange": 6000,
          "rcs": 0.05, "jammerRange": 35000, "hasDataLink": true,
          "gunAmmo": 600, "irMissiles": 4, "sarhMissiles": 2, "arhMissiles": 2,
          "flares": 150, "chaff": 150
        }
        """;

        var m = AircraftModelLoader.LoadJson(json);

        Assert.Equal("Fencer", m.Name);
        Assert.Equal(9500, m.Mass, 6);
        Assert.Equal(42, m.WingArea, 6);
        Assert.Equal(0.02, m.Cd0, 9);
        Assert.Equal(0.10, m.KInduced, 9);
        Assert.Equal(115_000, m.MaxThrust, 6);
        Assert.Equal(70_000, m.MilitaryThrust, 6);
        Assert.Equal(8, m.MaxG, 6);
        Assert.Equal(590, m.MaxSpeed, 6);
        Assert.Equal(130, m.StallSpeed, 6);
        Assert.Equal(3200, m.FuelCapacity, 6);
        Assert.Equal(0.85, m.FuelBurn, 9);
        Assert.Equal(400, m.FuelReserve, 6);
        Assert.Equal(16_000, m.MaxAltitude, 6);
        Assert.Equal(45_000, m.RadarRange, 6);
        Assert.Equal(6_000, m.VisualRange, 6);
        Assert.Equal(0.05, m.Rcs, 9);
        Assert.Equal(35_000, m.JammerRange, 6);
        Assert.True(m.HasDataLink);
        // Default weapons (the airframe's standard load).
        Assert.Equal(600, m.GunAmmo);
        Assert.Equal(4, m.IrMissiles);
        Assert.Equal(2, m.SarhMissiles);
        Assert.Equal(2, m.ArhMissiles);
        Assert.Equal(150, m.Flares);
        Assert.Equal(150, m.Chaff);
    }

    [Fact]
    public void LoadJson_Applies_Documented_Defaults_For_Omitted_Optional_Fields()
    {
        // rcs defaults to 1.0 (conventional) and jammerRange/hasDataLink to 0/false when
        // omitted — the loader must not leave them at a misleading zero/stealth value.
        const string json = """
        { "name": "Bare", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "fuelBurn": 1.0, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000 }
        """;

        var m = AircraftModelLoader.LoadJson(json);
        Assert.Equal(1.0, m.Rcs, 9);       // conventional, not stealth
        Assert.Equal(0, m.JammerRange, 9); // no jammer fitted
        Assert.False(m.HasDataLink);
        // Omitted weapons default to a weaponless airframe (0 each); countermeasures
        // default to 200 each, matching Loadout — not a misleading "fully loaded".
        Assert.Equal(0, m.GunAmmo);
        Assert.Equal(0, m.IrMissiles);
        Assert.Equal(0, m.SarhMissiles);
        Assert.Equal(0, m.ArhMissiles);
        Assert.Equal(200, m.Flares);
        Assert.Equal(200, m.Chaff);
    }

    [Fact]
    public void LoadJson_Empty_Throws()
    {
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson("null"));
    }

    // --- AircraftModelLoader: the shipped data files ----------------------------

    /// <summary>
    /// Range check with a descriptive failure message. (xUnit's <c>Assert.InRange</c>
    /// has no string-message overload, so a failing bound would otherwise be opaque.)
    /// </summary>
    private static void CheckRange(double value, double low, double high, string what)
        => Assert.True(value >= low && value <= high, $"{what} = {value} not in [{low}, {high}]");

    [Fact]
    public void Every_Shipped_Aircraft_File_Loads_With_Plausible_Values()
    {
        var dir = TestData.AircraftDataDir();
        var files = Directory.GetFiles(dir, "*.json");
        // The repo ships thirteen aircraft models; pin the set so a dropped file is caught.
        Assert.True(files.Length == 13, $"Expected the thirteen documented aircraft data files, found {files.Length}");

        foreach (var path in files)
        {
            var m = AircraftModelLoader.Load(path);
            var label = Path.GetFileName(path);

            Assert.False(string.IsNullOrWhiteSpace(m.Name), $"{label}: name is empty");
            CheckRange(m.Mass, 5_000, 50_000, $"{label} mass (kg)");
            CheckRange(m.WingArea, 20, 80, $"{label} wing area (m²)");
            CheckRange(m.Cd0, 0.01, 0.05, $"{label} Cd0");
            CheckRange(m.KInduced, 0.05, 0.30, $"{label} induced-drag k");
            Assert.True(m.MaxThrust > m.MilitaryThrust, $"{label}: max thrust must exceed military thrust");
            CheckRange(m.MaxThrust, 50_000, 450_000, $"{label} max thrust (N)");
            CheckRange(m.MaxG, 4, 12, $"{label} max G");
            CheckRange(m.MaxSpeed, 200, 900, $"{label} max speed (m/s)");
            Assert.True(m.StallSpeed < m.MaxSpeed, $"{label}: stall speed must be below max speed");
            CheckRange(m.StallSpeed, 80, 200, $"{label} stall speed (m/s)");
            CheckRange(m.FuelCapacity, 1_000, 15_000, $"{label} fuel capacity (kg)");
            Assert.True(m.FuelReserve < m.FuelCapacity, $"{label}: fuel reserve must be below capacity");
            CheckRange(m.FuelBurn, 0.1, 5.0, $"{label} fuel burn (kg/s)");
            CheckRange(m.MaxAltitude, 8_000, 20_000, $"{label} ceiling (m)");
            CheckRange(m.RadarRange, 20_000, 80_000, $"{label} radar range (m)");
            CheckRange(m.VisualRange, 1_000, 10_000, $"{label} visual range (m)");

            // Every shipped fighter carries at least a cannon and at least one air-to-air
            // missile — a silent zero (a schema drift dropping the weapon fields) would
            // otherwise field a weaponless airframe that can't fight.
            Assert.True(m.GunAmmo > 0, $"{label}: must carry gun rounds");
            Assert.True(m.IrMissiles + m.SarhMissiles + m.ArhMissiles > 0,
                $"{label}: must carry at least one air-to-air missile");
        }
    }

    [Fact]
    public void LoadDirectory_Loads_Every_Shipped_Aircraft_Keyed_By_Name()
    {
        var dir = TestData.AircraftDataDir();

        var roster = AircraftModelLoader.LoadDirectory(dir);

        // The repo ships thirteen aircraft; pin the exact set (by the name each file
        // declares) so a dropped or renamed file is caught here.
        var expected = new[]
        {
            "Fencer",
            "F-35C Lightning II", "F-22 Raptor", "F-15EX Eagle II", "F-16 Fighting Falcon",
            "F/A-18F Super Hornet", "Eurofighter Typhoon", "Su-35S Flanker-E", "J-20 Mighty Dragon",
            "Rafale C", "Gripen E", "MiG-29 Fulcrum", "J-10C Vigorous Dragon",
        };
        Assert.Equal(13, roster.Count);
        foreach (var name in expected)
            Assert.True(roster.ContainsKey(name), $"roster is missing '{name}'");

        // Each entry is a real, non-empty model (not a silent zero from a bad file).
        foreach (var (name, m) in roster)
        {
            Assert.Equal(name, m.Name);
            Assert.True(m.Mass > 0, $"{name}: mass must be positive");
            Assert.True(m.MaxThrust > 0, $"{name}: max thrust must be positive");
        }
    }

    // --- MapLoader: string round-trip -------------------------------------------

    [Fact]
    public void MapLoader_FlatMap_Produces_Area_With_Bases_And_Geo()
    {
        const string json = """
        {
          "name": "Coastal", "era": "Modern", "width": 10000, "depth": 12000,
          "blueBase": [1000, 1000, 0], "redBase": [9000, 11000, 0],
          "originLat": 10.5, "originLon": 20.25, "originAlt": 5,
          "terrain": { "type": "flat" }
        }
        """;

        var area = MapLoader.LoadJson(json);

        Assert.Equal("Coastal", area.Name);
        Assert.Equal(Era.Modern, area.Era);
        Assert.Equal(10_000, area.Width, 6);
        Assert.Equal(12_000, area.Depth, 6);
        Assert.Equal(1_000, area.BlueBase.X, 6);
        Assert.Equal(1_000, area.BlueBase.Y, 6);
        Assert.Equal(9_000, area.RedBase.X, 6);
        Assert.Equal(11_000, area.RedBase.Y, 6);
        Assert.IsType<FlatTerrain>(area.Terrain);
        Assert.Equal(10.5, area.Geo.OriginLat, 9);
        Assert.Equal(20.25, area.Geo.OriginLon, 9);
        Assert.Equal(5, area.Geo.OriginAlt, 9);
    }

    [Fact]
    public void MapLoader_TwoElement_Base_Defaults_Z_To_Zero()
    {
        const string json = """
        { "name": "Flat", "width": 5000, "depth": 5000,
          "blueBase": [500, 500], "redBase": [4500, 4500] }
        """;

        var area = MapLoader.LoadJson(json);
        Assert.Equal(0, area.BlueBase.Z, 9);
        Assert.Equal(0, area.RedBase.Z, 9);
        // No terrain block at all still yields flat ground, not a null.
        Assert.IsType<FlatTerrain>(area.Terrain);
    }

    [Fact]
    public void MapLoader_Heightmap_Builds_A_Sampling_Terrain()
    {
        const string json = """
        {
          "name": "Hill", "width": 10000, "depth": 10000,
          "blueBase": [1000, 1000, 0], "redBase": [9000, 9000, 0],
          "terrain": { "type": "heightmap", "grid": [[0, 100], [200, 300]],
                       "originX": 0, "originY": 0, "cellSize": 5000 }
        }
        """;

        var area = MapLoader.LoadJson(json);
        var terrain = Assert.IsType<HeightmapTerrain>(area.Terrain);

        // Sampling anywhere in the map yields an elevation within the grid's value range.
        for (var x = 0; x <= 10_000; x += 2_500)
            for (var y = 0; y <= 10_000; y += 2_500)
            {
                var h = terrain.HeightAt(x, y);
                CheckRange(h, 0, 300, $"HeightAt({x},{y})");
            }
    }

    [Fact]
    public void MapLoader_Empty_Throws()
    {
        Assert.Throws<InvalidDataException>(() => MapLoader.LoadJson("null"));
    }
}

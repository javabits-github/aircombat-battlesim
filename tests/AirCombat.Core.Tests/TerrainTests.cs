using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the terrain layer (Phase 6): the heightmap sampling convention (X1), ground
/// Z-sync (X2), AGL clutter (X3), the radar horizon (X4), and the data guards (X6, X9).
/// Also loads the sample heightmap maps and runs a battle over real terrain.
/// </summary>
public class TerrainTests
{
    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim(ITerrain? terrain = null, double width = 40_000) => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = width, Depth = width,
            BlueBase = new Vec3(width * 0.10, width * 0.10, 0),
            RedBase = new Vec3(width * 0.90, width * 0.90, 0),
            Terrain = terrain ?? FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Heading = 0,
        Speed = 300,
        Fuel = 2_000,
    };

    /// <summary>Locate the repo's <c>data/maps</c> directory by walking up from the test output.</summary>
    private static string MapsDataDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = new DirectoryInfo(Path.Combine(dir.FullName, "data", "maps"));
            if (candidate.Exists) return candidate.FullName;
        }
        throw new DirectoryNotFoundException($"Could not locate data/maps from {AppContext.BaseDirectory}");
    }

    // --- X1: heightmap [y][x] convention ----------------------------------------

    [Fact]
    public void Heightmap_Samples_As_Y_X_Not_Transposed()
    {
        // A single elevated cell at grid[7, 3] (row 7 = y, column 3 = x). If the sampling
        // were transposed (the X1 bug), the peak would appear at grid[3, 7] instead.
        var heights = new double[10, 10];
        heights[7, 3] = 1_000;
        var terrain = new HeightmapTerrain(heights, 0, 0, 4_000);

        // The peak cell (3, 7) center is at x = (3 + 0.5) * 4000 = 14000, y = (7 + 0.5) * 4000 = 30000.
        var peak = terrain.HeightAt(14_000, 30_000);
        var transposed = terrain.HeightAt(30_000, 14_000);
        Assert.True(peak > 500, $"Expected the peak at (14000, 30000), got {peak} m");
        Assert.True(transposed < 100, $"Expected low ground at the transposed location, got {transposed} m");
    }

    [Fact]
    public void Ridge_Map_Has_A_North_South_Ridge()
    {
        var area = MapLoader.Load(Path.Combine(MapsDataDir(), "ridge.json"));
        var terrain = Assert.IsType<HeightmapTerrain>(area.Terrain);

        // The ridge runs north-south at x = 20 km (column 5); the edges are low.
        var ridge = terrain.HeightAt(22_000, 2_000); // column 5, near the north edge
        var edge = terrain.HeightAt(2_000, 22_000); // column 0, near the south edge
        Assert.True(ridge > 1_000, $"Expected the ridge to be high, got {ridge} m");
        Assert.True(edge < 200, $"Expected the edge to be low, got {edge} m");
    }

    // --- X2: ground Z-sync -------------------------------------------------------

    [Fact]
    public void Ground_Unit_Syncs_Z_To_Terrain_Plus_Antenna()
    {
        // A 1000 m peak at the center; a radar placed on it should sit at 1000 + antenna.
        var heights = new double[10, 10];
        for (var x = 0; x < 10; x++)
            for (var y = 0; y < 10; y++)
                heights[y, x] = (x >= 4 && x <= 5 && y >= 4 && y <= 5) ? 1_000 : 0;
        var sim = NewSim(terrain: new HeightmapTerrain(heights, 0, 0, 4_000));

        var radar = new GroundRadar(sim.NextId())
        {
            Name = "Peak Radar",
            Faction = Faction.Red,
            Position = new Vec3(20_000, 20_000, 0), // on the peak, initially at sea level
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        radar.SyncToTerrain(sim);

        // The peak is 1000 m; the radar dish is 100 m above it, so Z = 1100 m.
        Assert.Equal(1_100, radar.Position.Z, 3);
    }

    // --- X3: AGL clutter ---------------------------------------------------------

    [Fact]
    public void Low_Agl_Target_Over_A_Ridge_Is_Cluttered()
    {
        // A 100 m ridge along x = 16-24 km. A target at 110 m MSL is 10 m AGL over it
        // (cluttered); one at 200 m MSL is 100 m AGL (clear). Both are within range,
        // horizon and LOS, so the clutter gate is the only differentiator.
        var heights = new double[10, 10];
        for (var x = 0; x < 10; x++)
            for (var y = 0; y < 10; y++)
                heights[y, x] = (x >= 4 && x <= 5) ? 100 : 0;
        var sim = NewSim(terrain: new HeightmapTerrain(heights, 0, 0, 4_000));

        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 100_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        radar.SyncToTerrain(sim);

        var low = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 110)); // 10 m AGL
        var high = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 200)); // 100 m AGL
        sim.Aircraft.Add(low); sim.Aircraft.Add(high);

        sim.GroundSensors.Update();

        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == low.Id); // cluttered
        Assert.Contains(radar.Contacts, c => c.TargetId == high.Id); // clear
    }

    // --- X4: radar horizon is a horizontal distance ------------------------------

    [Fact]
    public void Radar_Horizon_Uses_Horizontal_Range()
    {
        // A target whose *horizontal* range is within the horizon is detected, even though
        // its 3-D slant range is longer (X4: the horizon is a horizontal distance).
        var sim = NewSim(width: 200_000);
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 200_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // Horizon for a 100 m radar and a 100 m target ≈ 82 km. A target at 50 km horizontal
        // is within it; one at 100 km is beyond.
        var near = NewAircraft(sim, Faction.Blue, new Vec3(50_000, 0, 100));
        var far = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 0, 100));
        sim.Aircraft.Add(near); sim.Aircraft.Add(far);

        sim.GroundSensors.Update();

        Assert.Contains(radar.Contacts, c => c.TargetId == near.Id);
        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == far.Id);
    }

    // --- X6: heightmap data guard ------------------------------------------------

    [Fact]
    public void Heightmap_Zero_CellSize_Throws()
    {
        Assert.Throws<ArgumentException>(() => new HeightmapTerrain(new double[2, 2], 0, 0, 0));
    }

    // --- X9: map data guards -----------------------------------------------------

    [Fact]
    public void MapLoader_Short_Base_Throws()
    {
        const string json = """
        { "name": "Bad", "width": 5000, "depth": 5000,
          "blueBase": [500], "redBase": [4500, 4500] }
        """;
        Assert.Throws<InvalidDataException>(() => MapLoader.LoadJson(json));
    }

    [Fact]
    public void MapLoader_Ragged_Heightmap_Throws()
    {
        const string json = """
        { "name": "Bad", "width": 10000, "depth": 10000,
          "blueBase": [1000, 1000], "redBase": [9000, 9000],
          "terrain": { "type": "heightmap", "grid": [[0, 100], [200]], "cellSize": 5000 } }
        """;
        Assert.Throws<InvalidDataException>(() => MapLoader.LoadJson(json));
    }

    // --- Sample maps -------------------------------------------------------------

    [Fact]
    public void Sample_Maps_Load_With_Heightmap_Terrain()
    {
        var ridge = MapLoader.Load(Path.Combine(MapsDataDir(), "ridge.json"));
        Assert.IsType<HeightmapTerrain>(ridge.Terrain);
        Assert.Equal("Ridge", ridge.Name);

        var hills = MapLoader.Load(Path.Combine(MapsDataDir(), "hills.json"));
        Assert.IsType<HeightmapTerrain>(hills.Terrain);
        Assert.Equal("Hills", hills.Name);

        // The hills map's peak is at (14000, 30000); the transposed location is low (X1).
        var hillsTerrain = (HeightmapTerrain)hills.Terrain;
        Assert.True(hillsTerrain.HeightAt(14_000, 30_000) > 500, "hills peak should be high");
        Assert.True(hillsTerrain.HeightAt(30_000, 14_000) < 100, "transposed location should be low");
    }

    // --- Heightmap battle smoke --------------------------------------------------

    [Fact]
    public void Skirmish_On_A_Heightmap_Map_Runs()
    {
        var map = MapLoader.Load(Path.Combine(MapsDataDir(), "ridge.json"));
        var sim = Scenarios.Skirmish(TestData.Fencer(), 42).WithArea(map).Build();

        for (var i = 0; i < 2_000 && !sim.BattleOver; i++)
            sim.Tick(0.1);

        // The battle runs over real terrain without crashing; some aircraft survive.
        Assert.True(sim.Aircraft.Count(a => a.Alive) > 0, "Expected surviving aircraft");
    }
}

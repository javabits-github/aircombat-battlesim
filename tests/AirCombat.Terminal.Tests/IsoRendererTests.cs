using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for the isometric renderer's projection (<see cref="IsoRenderer.Project"/>) and
/// frame structure. The projection is a 2:1 diamond (ix = x−y, iy = (x+y)/2) with altitude
/// lifting the symbol up the screen, auto-fitted to the map size.
///
/// The assertions lean on the projection's *symmetry and ordering* rather than exact cell
/// values: for a square map the top/center/bottom share ix = 0 (so the same column exactly)
/// and the left/center/right share iy = d/2 (so the same row exactly). Those equalities hold
/// regardless of float truncation, and the row/column orderings are robust to ±1 cell.
/// </summary>
public class IsoRendererTests
{
    private const int Cols = 110;
    private const int MapRows = 24;

    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim(double width = 40_000, double depth = 40_000) => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = width, Depth = depth,
            BlueBase = new Vec3(width * 0.1, depth * 0.1, 0),
            RedBase = new Vec3(width * 0.9, depth * 0.9, 0),
            Terrain = FlatTerrain.Instance,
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

    private static IsoRenderer NewRenderer(BattleSimulation sim) => new(sim, Cols, MapRows, useColor: false);

    // --- Projection: the diamond -------------------------------------------------

    [Fact]
    public void Square_Map_Corners_Form_A_Diamond()
    {
        var sim = NewSim(40_000, 40_000);
        var r = NewRenderer(sim);

        var (topCol, topRow) = r.Project(new Vec3(0, 0, 0));
        var (rightCol, rightRow) = r.Project(new Vec3(40_000, 0, 0));
        var (bottomCol, bottomRow) = r.Project(new Vec3(40_000, 40_000, 0));
        var (leftCol, leftRow) = r.Project(new Vec3(0, 40_000, 0));
        var (centerCol, centerRow) = r.Project(new Vec3(20_000, 20_000, 0));

        // Top/center/bottom all have ix = 0, so they land on exactly the same column.
        Assert.Equal(topCol, centerCol);
        Assert.Equal(centerCol, bottomCol);

        // Left/center/right all have iy = d/2, so they land on exactly the same row.
        Assert.Equal(leftRow, centerRow);
        Assert.Equal(centerRow, rightRow);

        // The diamond is symmetric about the center column.
        Assert.Equal(centerCol - leftCol, rightCol - centerCol);

        // And the corners order correctly around the center.
        Assert.True(topRow < centerRow, $"top row {topRow} should be above center row {centerRow}");
        Assert.True(centerRow < bottomRow, $"center row {centerRow} should be above bottom row {bottomRow}");
        Assert.True(leftCol < centerCol, $"left col {leftCol} should be left of center col {centerCol}");
        Assert.True(centerCol < rightCol, $"center col {centerCol} should be left of right col {rightCol}");
    }

    [Fact]
    public void Center_Projects_To_The_Middle_Of_The_Grid()
    {
        var sim = NewSim(40_000, 40_000);
        var r = NewRenderer(sim);

        var (col, row) = r.Project(new Vec3(20_000, 20_000, 0));

        // The center of the map should land near the middle of the character grid,
        // within a couple of cells (the projection is auto-fitted with a 2-cell margin).
        Assert.InRange(col, Cols / 2 - 5, Cols / 2 + 5);
        Assert.InRange(row, MapRows / 2 - 3, MapRows / 2 + 3);
    }

    [Fact]
    public void Corners_Project_Within_The_Grid()
    {
        var sim = NewSim(40_000, 40_000);
        var r = NewRenderer(sim);

        var corners = new[]
        {
            new Vec3(0, 0, 0),
            new Vec3(40_000, 0, 0),
            new Vec3(40_000, 40_000, 0),
            new Vec3(0, 40_000, 0),
        };

        foreach (var c in corners)
        {
            var (col, row) = r.Project(c);
            Assert.InRange(col, 0, Cols - 1);
            Assert.InRange(row, 0, MapRows - 1);
        }
    }

    [Fact]
    public void Altitude_Lifts_Up_The_Screen()
    {
        var sim = NewSim(40_000, 40_000);
        var r = NewRenderer(sim);

        var (_, groundRow) = r.Project(new Vec3(20_000, 20_000, 0));
        var (_, highRow) = r.Project(new Vec3(20_000, 20_000, 10_000));

        // A higher aircraft is drawn higher on the screen (a smaller row index).
        Assert.True(highRow < groundRow, $"high row {highRow} should be above ground row {groundRow}");
        // The lift is proportional to altitude (10 km ≈ a few cells at this scale).
        Assert.InRange(groundRow - highRow, 1, 5);
    }

    [Fact]
    public void Zoom_Magnifies_The_Map_And_Pan_Shifts_The_View()
    {
        var sim = NewSim(40_000, 40_000);
        var r = new IsoRenderer(sim, Cols, MapRows, useColor: false);

        // At zoom 1× the whole map fits the frame: all four corners are in view.
        r.SetView(1.0, 20_000, 20_000);
        foreach (var corner in new[]
        {
            new Vec3(0, 0, 0), new Vec3(40_000, 0, 0),
            new Vec3(40_000, 40_000, 0), new Vec3(0, 40_000, 0),
        })
        {
            var (col, row) = r.Project(corner);
            Assert.InRange(col, 0, Cols - 1);
            Assert.InRange(row, 0, MapRows - 1);
        }

        // At zoom 2× the map is magnified: the top and bottom corners fall off the frame
        // (only the center of the map is visible) — this is what makes a 40 km battle
        // inspectable instead of a handful of glyphs.
        r.SetView(2.0, 20_000, 20_000);
        var (_, topRow) = r.Project(new Vec3(0, 0, 0));
        var (_, bottomRow) = r.Project(new Vec3(40_000, 40_000, 0));
        Assert.True(topRow < 0, $"at 2× the top corner should be off-screen (got row {topRow})");
        Assert.True(bottomRow >= MapRows, $"at 2× the bottom corner should be off-screen (got row {bottomRow})");

        // Panning to the top corner recenters the view on it, bringing it back into view.
        r.SetView(2.0, 0, 0);
        var (_, topRow2) = r.Project(new Vec3(0, 0, 0));
        Assert.InRange(topRow2, 0, MapRows - 1);
    }

    [Fact]
    public void A_Very_Short_Map_Does_Not_Collapse_To_One_Row()
    {
        var sim = NewSim(40_000, 40_000);
        // mapRows = 4 = 2*margin: the margin would consume the entire map, giving a zero
        // vertical scale (every entity on one row) without the clamp. The clamp keeps at
        // least 1 row of span so the diamond stays a (degenerate) diamond, not a line.
        var r = new IsoRenderer(sim, Cols, mapRows: 4, useColor: false);

        var (_, topRow) = r.Project(new Vec3(0, 0, 0));
        var (_, bottomRow) = r.Project(new Vec3(40_000, 40_000, 0));

        // The top and bottom corners of the diamond must land on different rows (top above
        // bottom) even for a degenerate 4-row map — they must not collapse onto one row.
        Assert.True(topRow < bottomRow,
            $"top row {topRow} should be above bottom row {bottomRow} (the diamond collapsed to one row)");
    }

    // --- Frame structure ---------------------------------------------------------

    [Fact]
    public void RenderMap_Draws_Bases_And_Aircraft()
    {
        var sim = NewSim(40_000, 40_000);
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(10_000, 20_000, 5_000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(30_000, 20_000, 5_000)));
        var r = NewRenderer(sim);

        var map = r.RenderMap();
        var lines = map.Split('\n');

        // 24 map rows, each exactly as wide as the grid (no color codes in plain mode).
        Assert.Equal(MapRows + 1, lines.Length); // trailing newline
        for (var i = 0; i < MapRows; i++)
            Assert.Equal(Cols, lines[i].Length);

        // The two airfields and both aircraft are drawn.
        Assert.Contains('B', lines.SelectMany(l => l));
        Assert.Contains('R', lines.SelectMany(l => l));
        Assert.Contains('b', lines.SelectMany(l => l));
        Assert.Contains('r', lines.SelectMany(l => l));
    }

    [Fact]
    public void RenderMap_Does_Not_Draw_Dead_Aircraft()
    {
        var sim = NewSim(40_000, 40_000);
        var dead = NewAircraft(sim, Faction.Red, new Vec3(30_000, 20_000, 5_000));
        dead.Alive = false;
        sim.Aircraft.Add(dead);
        var r = NewRenderer(sim);

        var map = r.RenderMap();

        // No red aircraft symbol should appear for a destroyed aircraft.
        Assert.DoesNotContain('r', map);
    }

    [Fact]
    public void RenderFrame_Has_The_Expected_Sections()
    {
        var sim = NewSim(40_000, 40_000);
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 20_000, 5_000));
        var squadron = new Squadron { Name = "Viper", Faction = Faction.Blue };
        squadron.Members.Add(leader);
        sim.Squadrons.Add(squadron);
        var r = NewRenderer(sim);

        var frame = r.RenderFrame(selectedSquadron: 0);

        Assert.Contains("AirCombat", frame);
        Assert.Contains("Test", frame);          // the area name
        Assert.Contains("Squadrons:", frame);
        Assert.Contains("Viper", frame);          // the squadron
        Assert.Contains("Events:", frame);
        Assert.Contains("q quit", frame);         // the controls line
    }

    [Fact]
    public void RenderFrame_Aligns_Squadron_Columns_For_Double_Digit_Indices()
    {
        var sim = NewSim(40_000, 40_000);
        // The modern scenario's twelve type names (longest: "Eurofighter", 11 chars).
        var names = new[] { "F-22", "F-35C", "F-15EX", "F-16", "Rafale", "Gripen", "Su-35S", "J-20", "F/A-18F", "Eurofighter", "MiG-29", "J-10C" };
        for (var i = 0; i < names.Length; i++)
        {
            var faction = i % 2 == 0 ? Faction.Blue : Faction.Red;
            var leader = NewAircraft(sim, faction, new Vec3(10_000, 20_000, 5_000));
            var squadron = new Squadron { Name = names[i], Faction = faction };
            squadron.Members.Add(leader);
            sim.Squadrons.Add(squadron);
        }
        var r = NewRenderer(sim);
        var lines = r.RenderFrame(selectedSquadron: 0).Split('\n');

        var start = Array.IndexOf(lines, "Squadrons:") + 1;
        for (var i = 0; i < names.Length; i++)
        {
            var line = lines[start + i];
            // The name column starts after the sel marker (1) + index field "[ 1]".."[12]" (4)
            // + a space (1) = column 6, for every row regardless of index digit count.
            Assert.True(line.IndexOf(names[i]) == 6, $"name column shifted on line: {line}");
        }
    }
}

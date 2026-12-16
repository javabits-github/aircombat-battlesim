using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;
using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// Tests for the web front-end's C# logic: the embedded data loading (<see cref="DataCatalog"/>),
/// the isometric map projection (<see cref="MapProjection"/>), the rendering rules
/// (<see cref="MapRenderer"/>), and the sim->frame bridge (<see cref="BattleRunner"/>).
/// Together these pin that the viewer consumes the simulation correctly and deterministically.
/// </summary>
public class WebFrontendTests
{
    // --- DataCatalog ---------------------------------------------------------

    [Fact]
    public void DataCatalog_Loads_Aircraft_And_Missiles_From_Embedded_Resources()
    {
        var data = new DataCatalog();

        // The Fencer is the skirmish airframe; the full roster and missile catalog load too.
        Assert.True(data.Aircraft.ContainsKey("Fencer"));
        Assert.True(data.Aircraft.Count >= 17, $"expected >= 17 aircraft, got {data.Aircraft.Count}");
        Assert.True(data.Missiles.Missiles.Count >= 19, $"expected >= 19 missiles, got {data.Missiles.Missiles.Count}");
    }

    [Fact]
    public void DataCatalog_Loads_Maps_From_Embedded_Resources()
    {
        var data = new DataCatalog();

        // The synthetic sample maps and the real-world Samos Strait map all load.
        Assert.Contains("Hills", data.Maps.Keys);
        Assert.Contains("Ridge", data.Maps.Keys);
        Assert.Contains("Samos Strait", data.Maps.Keys);

        // The real-world map carries a heightmap with real elevation (the Turkish coast
        // east of the strait rises above 500 m).
        var samos = data.Maps["Samos Strait"];
        Assert.IsType<HeightmapTerrain>(samos.Terrain);
        Assert.True(samos.Terrain.HeightAt(38_000, 20_000) > 400);
    }

    // --- MapProjection (isometric) -------------------------------------------

    [Fact]
    public void Projection_Maps_Map_Corners_To_An_Isometric_Diamond()
    {
        // A square 40x40 map (16 km altitude ceiling) into a 1000-unit view.
        var p = new MapProjection(40_000, 40_000, view: 1000);

        var sw = p.Project(0, 0, 0);
        var ne = p.Project(40_000, 40_000, 0);
        var se = p.Project(40_000, 0, 0);
        var nw = p.Project(0, 40_000, 0);

        // The four ground corners form a diamond: SW at the bottom, NE at the top
        // (north = up-left, east = up-right), SE at the right, NW at the left.
        Assert.Equal(500, sw.X, 1);
        Assert.Equal(500, ne.X, 1);
        Assert.True(ne.Y < sw.Y); // NE is above SW on screen
        Assert.True(se.X > nw.X); // SE is to the right of NW
        // The left/right corners sit at the diamond's vertical middle.
        Assert.Equal((sw.Y + ne.Y) / 2, se.Y, 1);
        Assert.Equal((sw.Y + ne.Y) / 2, nw.Y, 1);
        // The whole diamond fits inside the view.
        Assert.InRange(nw.X, 0, 1000);
        Assert.InRange(se.X, 0, 1000);
        Assert.InRange(ne.Y, 0, 1000);
        Assert.InRange(sw.Y, 0, 1000);
    }

    [Fact]
    public void Projection_Centers_A_NonSquare_Map()
    {
        // A 40x20 map: the uniform scale fits the width, leaving slack that is centered.
        var p = new MapProjection(40_000, 20_000, view: 1000);
        var c = p.Project(20_000, 10_000, 0);
        Assert.Equal(500, c.X, 1); // the map center is at the view's horizontal center
    }

    [Fact]
    public void Projection_Altitude_Lifts_Up_On_Screen()
    {
        var p = new MapProjection(40_000, 40_000, view: 1000);
        var ground = p.Project(20_000, 20_000, 0);
        var air = p.Project(20_000, 20_000, 10_000);
        Assert.Equal(ground.X, air.X, 6); // altitude doesn't move the point sideways
        Assert.True(air.Y < ground.Y); // ...but lifts it up on screen
    }

    // --- MapProjection (zoom / pan) ------------------------------------------

    [Fact]
    public void Projection_Default_View_Is_The_AutoFit()
    {
        // At zoom 1 with no pan, Project and ProjectBase agree (the view is the auto-fit).
        var p = new MapProjection(40_000, 40_000, view: 1000);
        var a = p.Project(10_000, 20_000, 5_000);
        var b = p.ProjectBase(10_000, 20_000, 5_000);
        Assert.Equal(a.X, b.X, 6);
        Assert.Equal(a.Y, b.Y, 6);
    }

    [Fact]
    public void Projection_Zoom_Magnifies_About_The_View_Center()
    {
        var p = new MapProjection(40_000, 40_000, view: 1000);
        var c = p.View / 2;
        var basePt = p.ProjectBase(10_000, 20_000, 0);
        p.SetView(2.0, 0, 0);
        var zoomed = p.Project(10_000, 20_000, 0);
        // A zoomed point is twice as far from the center as the base point.
        Assert.Equal(2 * (basePt.X - c), zoomed.X - c, 3);
        Assert.Equal(2 * (basePt.Y - c), zoomed.Y - c, 3);
    }

    [Fact]
    public void Projection_Pan_Shifts_The_View()
    {
        var p = new MapProjection(40_000, 40_000, view: 1000);
        var basePt = p.ProjectBase(10_000, 20_000, 0);
        p.SetView(1.0, 50, -30);
        var panned = p.Project(10_000, 20_000, 0);
        Assert.Equal(basePt.X + 50, panned.X, 3);
        Assert.Equal(basePt.Y - 30, panned.Y, 3);
    }

    [Fact]
    public void Projection_ViewTransform_Matches_Project()
    {
        // The terrain is transformed by ViewTransform while entities are re-projected by
        // Project; the two must land on the same points or the map would tear apart.
        var p = new MapProjection(40_000, 40_000, view: 1000);
        p.SetView(2.5, 40, -25);
        foreach (var (x, y, z) in new[] { (0.0, 0.0, 0.0), (40_000.0, 0.0, 0.0), (10_000.0, 30_000.0, 8_000.0) })
        {
            var basePt = p.ProjectBase(x, y, z);
            var (tx, ty) = ApplyViewTransform(p.ViewTransform, basePt.X, basePt.Y);
            var projected = p.Project(x, y, z);
            Assert.Equal(projected.X, tx, 0);
            Assert.Equal(projected.Y, ty, 0);
        }
    }

    [Fact]
    public void Projection_ViewUnitsPerMeter_Scales_With_Zoom()
    {
        var p = new MapProjection(40_000, 40_000, view: 1000);
        var at1 = p.ViewUnitsPerMeter;
        p.SetView(4.0, 0, 0);
        Assert.Equal(at1 * 4, p.ViewUnitsPerMeter, 6);
    }

    /// <summary>Apply an SVG <c>translate...translate...scale...translate</c> transform to a point.</summary>
    private static (double X, double Y) ApplyViewTransform(string transform, double x, double y)
    {
        var nums = System.Text.RegularExpressions.Regex.Matches(transform, @"-?\d+\.?\d*")
            .Select(m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
        Assert.Equal(7, nums.Length); // translate(a,b) translate(c,d) scale(s) translate(e,f)
        var (a, b, c, d, s, e, f) = (nums[0], nums[1], nums[2], nums[3], nums[4], nums[5], nums[6]);
        var px = x + e; var py = y + f; // rightmost (translate) applies first
        px *= s; py *= s;
        px += c; py += d;
        px += a; py += b;
        return (px, py);
    }

    // --- TerrainSampler ------------------------------------------------------

    [Fact]
    public void TerrainSampler_Reads_Cell_Centers_Exact()
    {
        var grid = new double[][]
        {
            new[] { 0.0, 100.0 },
            new[] { 100.0, 200.0 },
        };
        var s = new TerrainSampler(grid, 40_000, 40_000);

        // A cell's center (x = W*(c+0.5)/N) reads its own value exactly.
        Assert.Equal(0.0, s.HeightAt(10_000, 10_000), 6);   // cell (0, 0)
        Assert.Equal(200.0, s.HeightAt(30_000, 30_000), 6); // cell (1, 1)
    }

    [Fact]
    public void TerrainSampler_Interpolates_Bilinearly()
    {
        var grid = new double[][]
        {
            new[] { 0.0, 100.0 },
            new[] { 100.0, 200.0 },
        };
        var s = new TerrainSampler(grid, 40_000, 40_000);

        // The map center is the average of the four cells.
        Assert.Equal(100.0, s.HeightAt(20_000, 20_000), 6);
    }

    [Fact]
    public void TerrainSampler_Clamps_Outside_The_Grid()
    {
        var grid = new double[][]
        {
            new[] { 0.0, 100.0 },
            new[] { 100.0, 200.0 },
        };
        var s = new TerrainSampler(grid, 40_000, 40_000);

        // Beyond the map edges it holds the nearest edge cell's value.
        Assert.Equal(0.0, s.HeightAt(0, 0), 6);
        Assert.Equal(200.0, s.HeightAt(40_000, 40_000), 6);
    }

    // --- TerrainSurface ------------------------------------------------------

    [Fact]
    public void TerrainSurface_Builds_One_Quad_Per_Cell_Plus_The_Outline()
    {
        var grid = new double[4][];
        for (var r = 0; r < 4; r++) grid[r] = new double[4];
        var svg = TerrainSurface.Build(new MapProjection(40_000, 40_000), grid, 40_000, 40_000)!;

        // A 4x4 grid -> 16 quads + 4 edge outlines.
        Assert.Equal(16, CountOccurrences(svg, "<polygon"));
        Assert.Equal(4, CountOccurrences(svg, "<polyline"));
    }

    [Fact]
    public void TerrainSurface_Returns_Null_For_A_Flat_Map()
    {
        Assert.Null(TerrainSurface.Build(new MapProjection(40_000, 40_000), null, 40_000, 40_000));
    }

    [Fact]
    public void TerrainSurface_Colors_Cells_By_The_Elevation_Ramp()
    {
        // Sea everywhere except one high cell.
        var grid = new double[][]
        {
            new[] { 0.0, 0.0, 0.0, 0.0 },
            new[] { 0.0, 2000.0, 0.0, 0.0 },
            new[] { 0.0, 0.0, 0.0, 0.0 },
            new[] { 0.0, 0.0, 0.0, 0.0 },
        };
        var svg = TerrainSurface.Build(new MapProjection(40_000, 40_000), grid, 40_000, 40_000)!;

        // The high cell is colored by the peak stop; the sea cells by the sea stop.
        Assert.Contains("rgb(201,201,194)", svg); // peak (>= 1500 m)
        Assert.Contains("rgb(14,24,48)", svg);   // sea
    }

    [Fact]
    public void TerrainSurface_Paints_Far_Cells_Before_Near_ones()
    {
        var grid = new double[4][];
        for (var r = 0; r < 4; r++) grid[r] = new double[4];
        var svg = TerrainSurface.Build(new MapProjection(40_000, 40_000), grid, 40_000, 40_000)!;

        // The first quad drawn is the far (NE) corner - high on screen (small y); the last
        // is the near (SW) corner - low on screen (large y).
        var polys = ExtractPolygons(svg);
        Assert.True(FirstPointY(polys[0]) < FirstPointY(polys[^1]));
    }

    [Fact]
    public void TerrainSurface_Uses_Base_Coordinates_Ignoring_Zoom_And_Pan()
    {
        var grid = new double[4][];
        for (var r = 0; r < 4; r++) grid[r] = new double[4];
        var proj = new MapProjection(40_000, 40_000);
        proj.SetView(2.5, 40, -25); // a zoomed/panned view
        var svg = TerrainSurface.Build(proj, grid, 40_000, 40_000)!;

        // The fragment must be in auto-fit (base) coordinates: the first quad's first vertex
        // (the far corner, (30000, 30000) on a flat map) matches ProjectBase, not Project.
        var (ex, ey) = proj.ProjectBase(30_000, 30_000, 0);
        var (px, py) = FirstPoint(ExtractPolygons(svg)[0]);
        Assert.Equal(ex, px, 1);
        Assert.Equal(ey, py, 1);
        // And the zoomed projection would put it somewhere else (so the test is meaningful).
        var (zx, _) = proj.Project(30_000, 30_000, 0);
        Assert.NotEqual(zx, px, 1);
    }

    private static int CountOccurrences(string text, string token)
    {
        var count = 0;
        var i = 0;
        while ((i = text.IndexOf(token, i, StringComparison.Ordinal)) >= 0) { count++; i += token.Length; }
        return count;
    }

    private static List<string> ExtractPolygons(string svg)
    {
        var list = new List<string>();
        var start = 0;
        while ((start = svg.IndexOf("<polygon", start, StringComparison.Ordinal)) >= 0)
        {
            var end = svg.IndexOf("/>", start, StringComparison.Ordinal) + 2;
            list.Add(svg[start..end]);
            start = end;
        }
        return list;
    }

    private static double FirstPointY(string polygon)
    {
        // points="x1,y1 x2,y2 ..." -> the y of the first vertex.
        var marker = "points=\"";
        var pts = polygon[(polygon.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..];
        pts = pts[..pts.IndexOf('"', StringComparison.Ordinal)];
        var first = pts.Split(' ')[0];
        return double.Parse(first.Split(',')[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static (double X, double Y) FirstPoint(string polygon)
    {
        // points="x1,y1 x2,y2 ..." -> the first vertex.
        var marker = "points=\"";
        var pts = polygon[(polygon.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..];
        pts = pts[..pts.IndexOf('"', StringComparison.Ordinal)];
        var first = pts.Split(' ')[0].Split(',');
        return (double.Parse(first[0], System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(first[1], System.Globalization.CultureInfo.InvariantCulture));
    }

    // --- ScaleBar ------------------------------------------------------------

    [Fact]
    public void ScaleBar_NiceDistance_Rounds_To_1_2_5_Powers()
    {
        Assert.Equal(1_000, ScaleBar.NiceDistance(1_234));
        Assert.Equal(2_000, ScaleBar.NiceDistance(2_300));
        Assert.Equal(5_000, ScaleBar.NiceDistance(5_600));
        Assert.Equal(10_000, ScaleBar.NiceDistance(8_000));
        Assert.Equal(500, ScaleBar.NiceDistance(500));
        Assert.Equal(1_000, ScaleBar.NiceDistance(0)); // degenerate input -> a sane default
    }

    [Fact]
    public void ScaleBar_FormatDistance_Switches_Between_Meters_And_Kilometers()
    {
        Assert.Equal("5 km", ScaleBar.FormatDistance(5_000));
        Assert.Equal("2.5 km", ScaleBar.FormatDistance(2_500));
        Assert.Equal("500 m", ScaleBar.FormatDistance(500));
    }

    [Fact]
    public void ScaleBar_Choose_Picks_A_Nice_Distance_Whose_Bar_Stays_Comfortable()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        var (meters, length) = ScaleBar.Choose(proj.ViewUnitsPerMeter, 120);

        // The distance is a nice round value and the bar stays a comfortable size.
        Assert.InRange(meters, 1_000, 10_000);
        Assert.InRange(length, 120 * 0.5, 120 * 1.5);

        // Zooming in 4x shrinks the represented distance.
        proj.SetView(4.0, 0, 0);
        var (meters4, _) = ScaleBar.Choose(proj.ViewUnitsPerMeter, 120);
        Assert.True(meters4 < meters);
    }

    // --- MapRenderer ---------------------------------------------------------

    private static FrameData TestFrame() => new()
    {
        MapWidth = 40_000,
        MapDepth = 40_000,
        BlueBaseX = 4_000, BlueBaseY = 4_000,
        RedBaseX = 36_000, RedBaseY = 36_000,
        Entities = new[]
        {
            new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, Faction = (int)Faction.Blue, X = 10_000, Y = 10_000, Z = 8_000, Alive = true, Heading = 0 },
            new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, Faction = (int)Faction.Red, X = 20_000, Y = 20_000, Z = 0, Alive = false },
            new EntityData { Id = 3, Kind = (int)EntityKind.Missile, Faction = (int)Faction.Blue, X = 15_000, Y = 15_000, Alive = true },
            new EntityData { Id = 4, Kind = (int)EntityKind.Missile, Faction = (int)Faction.Blue, X = 15_000, Y = 15_000, Alive = false },
        },
    };

    [Fact]
    public void Renderer_Draws_Live_Aircraft_Skips_Dead_Missiles()
    {
        var drawables = MapRenderer.Render(TestFrame());

        // Live aircraft + dead-aircraft wreck + live missile = 3 (the dead missile is skipped).
        Assert.Equal(3, drawables.Count);
        Assert.Contains(drawables, d => d.Shape == "aircraft");
        Assert.Contains(drawables, d => d.Shape == "wreck");
        Assert.Contains(drawables, d => d.Shape == "missile");
        Assert.DoesNotContain(drawables, d => d.Id == 4); // dead missile not drawn
    }

    [Fact]
    public void Renderer_Colors_Aircraft_By_Faction()
    {
        var drawables = MapRenderer.Render(TestFrame());
        var aircraft = drawables.Single(d => d.Shape == "aircraft");
        Assert.Equal("#3b82f6", aircraft.Fill); // blue
    }

    [Fact]
    public void Renderer_Scales_Aircraft_Size_By_Altitude()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Z = 0, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, X = 20_000, Y = 20_000, Z = 15_000, Alive = true },
            },
        };
        var drawables = MapRenderer.Render(frame);
        var (low, high) = (drawables.Single(d => d.Id == 1), drawables.Single(d => d.Id == 2));
        // At 15 km the jet is twice the size of one at sea level.
        Assert.Equal(low.Size * 2, high.Size, 3);
    }

    [Fact]
    public void Renderer_Orients_Aircraft_By_Heading_On_The_Isometric_Plane()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Z = 5_000, Alive = true, Heading = 0 },
                new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, X = 20_000, Y = 20_000, Z = 5_000, Alive = true, Heading = Math.PI / 2 },
            },
        };
        var drawables = MapRenderer.Render(frame);

        // Every symbol is laid on the tilted ground plane via the isometric matrix...
        Assert.All(drawables, d => Assert.Contains(MapProjection.PlaneMatrix, d.Transform));
        // ...and a jet's dart is rotated by its heading (0 = north, clockwise).
        Assert.Contains("rotate(-0.0)", drawables.Single(d => d.Id == 1).Transform); // north
        Assert.Contains("rotate(-90.0)", drawables.Single(d => d.Id == 2).Transform); // east
    }

    [Fact]
    public void Renderer_Gives_Altitude_A_Drop_Line()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Z = 10_000, Alive = true },
            },
        };
        var d = MapRenderer.Render(frame).Single();
        // The ground point projects lower on screen than the aircraft (altitude = up),
        // so the viewer can draw a vertical drop line between them.
        Assert.True(d.GroundPy > d.Py);
    }

    [Fact]
    public void Renderer_Lands_Drop_Lines_On_The_Terrain_Surface()
    {
        // A 4x4 grid with a 100 m hill in the middle (row 0 = south).
        var grid = new double[][]
        {
            new[] { 0.0, 0.0, 0.0, 0.0 },
            new[] { 0.0, 100.0, 100.0, 0.0 },
            new[] { 0.0, 100.0, 100.0, 0.0 },
            new[] { 0.0, 0.0, 0.0, 0.0 },
        };
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            TerrainGrid = grid,
            Entities = new[]
            {
                // Above the hill (cell (1,1)'s center) and above the sea (cell (0,0)'s center).
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 15_000, Y = 15_000, Z = 10_000, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, X = 5_000, Y = 5_000, Z = 10_000, Alive = true },
            },
        };
        var (hill, sea) = (MapRenderer.Render(frame).Single(d => d.Id == 1),
                           MapRenderer.Render(frame).Single(d => d.Id == 2));

        var proj = new MapProjection(40_000, 40_000);
        // The hill's drop line lands on the 100 m surface, not on sea level...
        Assert.Equal(proj.Project(15_000, 15_000, 100).Y, hill.GroundPy, 3);
        // ...while the sea's still lands at z = 0.
        Assert.Equal(proj.Project(5_000, 5_000, 0).Y, sea.GroundPy, 3);
        // The hill lifts its ground point up on screen relative to the sea's.
        Assert.True(hill.GroundPy < sea.GroundPy);
    }

    [Fact]
    public void Renderer_Labels_Aircraft_With_Their_Callsigns()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, Name = "Viper 1", X = 10_000, Y = 10_000, Z = 5_000, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, Name = "Raptor 2", X = 20_000, Y = 20_000, Alive = false },
                new EntityData { Id = 3, Kind = (int)EntityKind.Missile, Name = "AIM-120D-0007", X = 15_000, Y = 15_000, Alive = true },
            },
        };
        var drawables = MapRenderer.Render(frame);

        Assert.Equal("Viper 1", drawables.Single(d => d.Id == 1).Label);
        Assert.Equal("Raptor 2", drawables.Single(d => d.Id == 2).Label); // wrecks keep their callsign
        Assert.Equal("", drawables.Single(d => d.Id == 3).Label); // missiles stay unlabeled dots
    }

    [Fact]
    public void Renderer_Gives_Aircraft_A_Hover_Tooltip()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, Name = "Viper 1", Faction = (int)Faction.Blue,
                    X = 10_000, Y = 10_000, Z = 8_000, Alive = true, Airspeed = 250, Heading = Math.PI / 2 },
            },
        };
        var d = MapRenderer.Render(frame).Single();
        Assert.Contains("Viper 1", d.Tooltip);
        Assert.Contains("Blue", d.Tooltip);
        Assert.Contains("26247 ft", d.Tooltip); // 8000 m = 26,246.7 ft — the display speaks feet
        Assert.Contains("486 kt", d.Tooltip);   // 250 m/s = 486 kt
        Assert.Contains("90°", d.Tooltip);
    }

    [Fact]
    public void Renderer_Paints_Ground_Before_Aircraft()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.GroundStation, X = 5_000, Y = 5_000, Alive = true },
            },
        };
        var drawables = MapRenderer.Render(frame);
        // Ground (layer 0) is painted before aircraft (layer 2), so aircraft overdraw it.
        Assert.True(drawables[0].Layer < drawables[^1].Layer);
        Assert.Equal("ground", drawables[0].Shape);
        Assert.Equal("aircraft", drawables[^1].Shape);
    }

    [Fact]
    public void Renderer_Uses_The_Supplied_Projection()
    {
        // The view passes its zoomed/panned projection; the drawables must follow it.
        var proj = new MapProjection(40_000, 40_000);
        proj.SetView(2.0, 0, 0);
        var drawables = MapRenderer.Render(TestFrame(), proj);

        var aircraft = drawables.Single(d => d.Shape == "aircraft");
        var expected = proj.Project(10_000, 10_000, 8_000);
        Assert.Equal(expected.X, aircraft.Px, 3);
        Assert.Equal(expected.Y, aircraft.Py, 3);
    }

    // --- BattleRunner --------------------------------------------------------

    [Fact]
    public void BuildFrame_Reports_Map_Bases_And_Entities()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var frame = runner.BuildFrame();

        Assert.Equal(40_000, frame.MapWidth, 3);
        Assert.Equal(40_000, frame.MapDepth, 3);
        Assert.Equal(4_000, frame.BlueBaseX, 3);
        Assert.Equal(36_000, frame.RedBaseX, 3);
        // The frame carries every entity the sim reports.
        Assert.Equal(runner.Sim.AllEntities.Count(), frame.Entities.Length);
    }

    [Fact]
    public void BuildFrame_Samples_Terrain_For_A_Heightmap_Map()
    {
        var data = new DataCatalog();
        var runner = new BattleRunner(data, "skirmish", seed: 1, mapName: "Samos Strait");
        var frame = runner.BuildFrame();

        // The frame carries the sampled terrain grid (40x40, row 0 = south) and its max.
        Assert.NotNull(frame.TerrainGrid);
        Assert.Equal(40, frame.TerrainGrid!.Length);
        Assert.Equal(40, frame.TerrainGrid[0].Length);
        Assert.True(frame.TerrainMaxHeight > 0);

        // The sim itself runs over the real map's terrain.
        Assert.Equal("Samos Strait", runner.Sim.Area.Name);
        Assert.IsType<HeightmapTerrain>(runner.Sim.Area.Terrain);
    }

    [Fact]
    public void BuildFrame_Has_No_Terrain_For_The_Flat_Default_Map()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var frame = runner.BuildFrame();

        Assert.Null(frame.TerrainGrid);
        Assert.Equal(0, frame.TerrainMaxHeight, 6);
    }

    [Fact]
    public void BuildScenario_Applies_The_Chosen_Map()
    {
        var data = new DataCatalog();
        var sim = BattleRunner.BuildScenario(data, "skirmish", seed: 1, mapName: "Samos Strait");

        Assert.Equal("Samos Strait", sim.Area.Name);
        Assert.IsType<HeightmapTerrain>(sim.Area.Terrain);
    }

    [Fact]
    public void BuildScenario_Scales_The_Modern_Area_On_The_Default_Map()
    {
        var data = new DataCatalog();

        // x0.1 on the modern scenario + flat default map -> a 40x40 km box (0.1x the 400x400 era default).
        var sim = BattleRunner.BuildScenario(data, "modern", seed: 1, scale: 0.1);
        Assert.Equal(40_000, sim.Area.Width, 3);
        Assert.Equal(40_000, sim.Area.Depth, 3);
    }

    [Fact]
    public void BuildScenario_Ignores_Scale_For_A_Real_Map_Or_Skirmish()
    {
        var data = new DataCatalog();

        // A real map is fixed-size: the scale must not stretch it (or the scaled placements
        // would land out of bounds). The map override wins, so the area stays 40x40.
        var onMap = BattleRunner.BuildScenario(data, "modern", seed: 1, mapName: "Samos Strait", scale: 10);
        Assert.Equal(40_000, onMap.Area.Width, 3);

        // Skirmish is a fixed 40x40 dogfight: the scale is ignored too.
        var skirmish = BattleRunner.BuildScenario(data, "skirmish", seed: 1, scale: 10);
        Assert.Equal(40_000, skirmish.Area.Width, 3);
    }

    [Fact]
    public void BuildFrame_Names_Aircraft_By_Unique_Callsign()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var aircraft = runner.BuildFrame().Entities.Where(e => e.Kind == (int)EntityKind.Aircraft).ToArray();

        // Every aircraft carries its callsign (squadron name + number), and they are unique.
        Assert.All(aircraft, e => Assert.False(string.IsNullOrEmpty(e.Name)));
        Assert.Equal(aircraft.Length, aircraft.Select(e => e.Name).Distinct().Count());
        Assert.Contains(aircraft, e => e.Name.StartsWith("Viper"));
    }

    [Fact]
    public void Skirmish_Fields_Four_Squadrons_Of_Four()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var aircraft = runner.Sim.Aircraft.Count;
        Assert.Equal(16, aircraft); // 4 squadrons x 4 aircraft
    }

    [Fact]
    public void BuildFrame_Includes_Squadron_Data()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var frame = runner.BuildFrame();

        // The skirmish fields four squadrons (two per faction), each with four aircraft.
        Assert.Equal(4, frame.Squadrons.Length);
        Assert.Equal(2, frame.Squadrons.Count(s => s.Faction == (int)Faction.Blue));
        Assert.Equal(2, frame.Squadrons.Count(s => s.Faction == (int)Faction.Red));
        Assert.All(frame.Squadrons, s =>
        {
            Assert.False(string.IsNullOrEmpty(s.Name));
            Assert.Equal(4, s.Total);
            Assert.Equal(4, s.Alive); // a fresh battle: no losses yet
            Assert.NotNull(s.LeaderCallsign);
        });
        // The frame's squadron list mirrors the sim's (names and order).
        Assert.Equal(runner.Sim.Squadrons.Count, frame.Squadrons.Length);
        Assert.Equal(runner.Sim.Squadrons[0].Name, frame.Squadrons[0].Name);
        Assert.Equal((int)runner.Sim.Squadrons[0].Order.Kind, frame.Squadrons[0].Order);
    }

    [Fact]
    public void BuildAar_Reports_The_Battle_With_Its_Kills_And_Events()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var blue = runner.Sim.Aircraft.First(a => a.Faction == Faction.Blue);
        var red = runner.Sim.Aircraft.First(a => a.Faction == Faction.Red);

        // A synthesized kill + a radio call, then the report: it carries the battle's
        // label and seed, the kill resolved to the participants' names, the tally, and
        // the event snapshot (the AAR's own semantics are pinned in the Core suite).
        runner.Sim.ShotRecords.Add(new Shot(5.0, "AIM-120D", blue.Id, Faction.Blue, red.Id, Faction.Red,
            ShotOutcome.Kill, Decoyed: false, GatePredictedHit: false, ClosestApproach: 2.0));
        FlightModel.Destroy(red, "test");
        runner.Sim.RaiseEvent(SimEventType.Radio, "Bandit, six o'clock!");

        var aar = runner.BuildAar();
        Assert.Equal("skirmish", aar.Label); // the battle's scenario name
        Assert.Equal(1, aar.Seed);
        Assert.False(aar.BattleOver); // one jet down doesn't end a four-vs-four dogfight
        Assert.Null(aar.Result);
        var kill = Assert.Single(aar.Kills);
        Assert.Equal(blue.Callsign, kill.Launcher);
        Assert.Equal(red.Callsign, kill.Target);
        Assert.Equal(1, aar.Outcome.BlueKills);
        Assert.Contains(aar.Events, e => e.Type == SimEventType.Radio && e.Message == "Bandit, six o'clock!");
    }

    [Fact]
    public void BuildAar_Is_Deterministic_For_The_Same_Scenario_And_Seed()
    {
        // The report inherits the battle's determinism: the same scenario + seed rebuild
        // the same report (the kills, the tally, the stream) through the same bridge.
        AarReport Build()
        {
            var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 7);
            var blue = runner.Sim.Aircraft.First(a => a.Faction == Faction.Blue);
            var red = runner.Sim.Aircraft.First(a => a.Faction == Faction.Red);
            runner.Sim.ShotRecords.Add(new Shot(5.0, "AIM-120D", blue.Id, Faction.Blue, red.Id, Faction.Red,
                ShotOutcome.Kill, Decoyed: false, GatePredictedHit: true, ClosestApproach: 2.0));
            FlightModel.Destroy(red, "test");
            runner.Sim.RaiseEvent(SimEventType.Radio, "Bandit, six o'clock!");
            return runner.BuildAar();
        }

        var a = Build();
        var b = Build();
        Assert.Equal(a.Label, b.Label);
        Assert.Equal(a.Seed, b.Seed);
        Assert.Equal(a.Kills, b.Kills); // records compare by value
        Assert.Equal(a.Events.Count, b.Events.Count);
        Assert.Equal(a.Events, b.Events);
        Assert.Equal(a.Outcome.BlueKills, b.Outcome.BlueKills);
    }

    [Fact]
    public void IssueOrder_Sets_The_Squadrons_Order_With_A_Task_Point()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var sim = runner.Sim;
        for (var i = 0; i < 20; i++) runner.Step(); // let the sensors build a picture

        Assert.True(runner.IssueOrder(0, OrderKind.Engage));

        var s = sim.Squadrons[0];
        Assert.Equal(OrderKind.Engage, s.Order.Kind);
        Assert.NotNull(s.Order.Point);

        // The task point is the leader's nearest detected contact (honest sensing), or the
        // area center when the leader sees nothing.
        var leader = s.Leader!;
        var expected = leader.Contacts.Count == 0
            ? sim.Area.Center
            : leader.Contacts.OrderBy(c => c.Range).First().EstimatedPosition;
        var point = s.Order.Point.Value; // Vec3 is a struct: .Value, not !
        Assert.Equal(expected.X, point.X, 3);
        Assert.Equal(expected.Y, point.Y, 3);
        Assert.Equal(expected.Z, point.Z, 3);
    }

    [Fact]
    public void IssueOrder_Hold_And_Rtb_Change_The_Order()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var s = runner.Sim.Squadrons[0]; // starts with an Engage order

        Assert.True(runner.IssueOrder(0, OrderKind.Hold));
        Assert.Equal(OrderKind.Hold, s.Order.Kind);
        Assert.Null(s.Order.Point);

        Assert.True(runner.IssueOrder(0, OrderKind.Rtb));
        Assert.Equal(OrderKind.Rtb, s.Order.Kind);
        Assert.Null(s.Order.Point);

        // The order is reported as a battle event (the HUD log shows it).
        Assert.Contains("ordered Rtb", string.Join("\n", runner.Sim.Events.Select(e => e.Message)));
    }

    [Fact]
    public void IssueOrder_Ignores_Out_Of_Range_Squadrons()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);

        Assert.False(runner.IssueOrder(-1, OrderKind.Engage));
        Assert.False(runner.IssueOrder(runner.Sim.Squadrons.Count, OrderKind.Engage));
        Assert.False(runner.IssueOrder(99, OrderKind.Rtb));
    }

    [Fact]
    public void IssueOrder_Ignores_A_Wiped_Out_Squadron()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var s = runner.Sim.Squadrons[1];
        var orderBefore = s.Order.Kind;
        foreach (var m in s.Members) m.Alive = false; // simulate a wipeout

        Assert.False(runner.IssueOrder(1, OrderKind.Engage));
        Assert.Equal(orderBefore, s.Order.Kind); // unchanged
    }

    [Fact]
    public void Orders_Preserve_Determinism()
    {
        var data = new DataCatalog();
        var a = new BattleRunner(data, "skirmish", seed: 42);
        var b = new BattleRunner(data, "skirmish", seed: 42);

        for (var i = 0; i < 50; i++) { a.Step(); b.Step(); }
        a.IssueOrder(0, OrderKind.Engage);
        b.IssueOrder(0, OrderKind.Engage);
        a.IssueOrder(2, OrderKind.Hold);
        b.IssueOrder(2, OrderKind.Hold);
        for (var i = 0; i < 50; i++) { a.Step(); b.Step(); }

        var fa = a.BuildFrame();
        var fb = b.BuildFrame();
        Assert.Equal(fa.Time, fb.Time, 9);
        Assert.Equal(fa.Entities.Length, fb.Entities.Length);
        for (var i = 0; i < fa.Entities.Length; i++)
        {
            Assert.Equal(fa.Entities[i].X, fb.Entities[i].X, 6);
            Assert.Equal(fa.Entities[i].Y, fb.Entities[i].Y, 6);
            Assert.Equal(fa.Entities[i].Z, fb.Entities[i].Z, 6);
        }
    }

    [Fact]
    public void Step_Advances_Battle_Time()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        for (var i = 0; i < 10; i++) runner.Step();
        Assert.Equal(1.0, runner.Sim.Time, 6); // 10 x 0.1 s
    }

    [Fact]
    public void BuildFrame_Is_Deterministic_For_A_Given_Seed()
    {
        var data = new DataCatalog();
        var a = new BattleRunner(data, "skirmish", seed: 42);
        var b = new BattleRunner(data, "skirmish", seed: 42);

        for (var i = 0; i < 50; i++) { a.Step(); b.Step(); }

        var fa = a.BuildFrame();
        var fb = b.BuildFrame();
        Assert.Equal(fa.Time, fb.Time, 9);
        Assert.Equal(fa.Entities.Length, fb.Entities.Length);
        for (var i = 0; i < fa.Entities.Length; i++)
        {
            Assert.Equal(fa.Entities[i].X, fb.Entities[i].X, 6);
            Assert.Equal(fa.Entities[i].Y, fb.Entities[i].Y, 6);
            Assert.Equal(fa.Entities[i].Z, fb.Entities[i].Z, 6);
        }
    }

    [Fact]
    public void BuildFrame_Reflects_Motion_Over_Time()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 7);
        var sumX0 = runner.BuildFrame().Entities.Where(e => e.Kind == (int)EntityKind.Aircraft).Sum(e => e.X);

        for (var i = 0; i < 100; i++) runner.Step(); // 10 s of battle

        var sumX1 = runner.BuildFrame().Entities.Where(e => e.Kind == (int)EntityKind.Aircraft).Sum(e => e.X);
        Assert.NotEqual(sumX0, sumX1, 3); // the aircraft moved
    }
}

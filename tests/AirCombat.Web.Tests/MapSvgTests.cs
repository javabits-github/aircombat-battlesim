using AirCombat.Frontend.Shared;
using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// Tests for <see cref="MapSvg"/>: the pure SVG string helpers the map view renders with
/// (the shapes, the ground diamond + grid, the base placement, the scale bar, and the
/// callsign labels). These pin the geometry and formatting rules the viewer depends on.
/// </summary>
public class MapSvgTests
{
    // --- FormatTime ----------------------------------------------------------

    [Fact]
    public void FormatTime_Formats_As_Minutes_Seconds()
    {
        Assert.Equal("00:00", MapSvg.FormatTime(0));
        Assert.Equal("01:30", MapSvg.FormatTime(90));   // 90 s = 1 m 30 s
        Assert.Equal("02:05", MapSvg.FormatTime(125));
    }

    [Fact]
    public void FormatTime_Minutes_Roll_Past_Sixty()
    {
        // A long battle: the minutes are not wrapped into hours.
        Assert.Equal("61:01", MapSvg.FormatTime(3661)); // 61 m 1 s
    }

    // --- AircraftPoints (the dart) -------------------------------------------

    [Fact]
    public void AircraftPoints_Is_A_FourPoint_Dart_NoseUp()
    {
        var pts = MapSvg.AircraftPoints(10).Split(' ');

        // Four vertices: nose, left wing, tail notch, right wing.
        Assert.Equal(4, pts.Length);

        // The nose is straight up (north, +Y) at (0, s)...
        Assert.Equal("0,10.0", pts[0]);
        // ...and the tail notch is straight down at (0, -0.3 s).
        Assert.Equal("0,-3.0", pts[2]);
    }

    [Fact]
    public void AircraftPoints_Is_Symmetric_About_The_Vertical_Axis()
    {
        var pts = MapSvg.AircraftPoints(10).Split(' ');
        var (lx, ly) = ParsePoint(pts[1]);
        var (rx, ry) = ParsePoint(pts[3]);

        // The two wing tips are mirror images: equal and opposite x, the same y.
        Assert.Equal(-rx, lx, 6);
        Assert.Equal(ry, ly, 6);
        // The wings sweep back (below the nose) and out to the sides.
        Assert.True(Math.Abs(lx) > 0);
        Assert.True(ly < 10); // below the nose
    }

    // --- WreckPath (the crash X) ---------------------------------------------

    [Fact]
    public void WreckPath_Is_Two_Crossing_Diagonals()
    {
        var path = MapSvg.WreckPath(5);

        // An "X": one diagonal from top-left to bottom-right, the other from bottom-left to
        // top-right. Both are centered on the origin and symmetric.
        Assert.Contains("M -5.0,-5.0", path);
        Assert.Contains("L 5.0,5.0", path);
        Assert.Contains("M -5.0,5.0", path);
        Assert.Contains("L 5.0,-5.0", path);
    }

    // --- MapDiamondPoints ----------------------------------------------------

    [Fact]
    public void MapDiamondPoints_Forms_An_Isometric_Diamond()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        var pts = MapSvg.MapDiamondPoints(proj, 40_000, 40_000).Split(' ')
            .Select(ParsePoint).ToArray();

        // The four ground corners: SW (bottom), SE (right), NE (top), NW (left).
        var (swX, swY) = pts[0];
        var (seX, seY) = pts[1];
        var (neX, neY) = pts[2];
        var (nwX, nwY) = pts[3];

        // NE is above SW on screen; SE is to the right of NW.
        Assert.True(neY < swY);
        Assert.True(seX > nwX);
        // The left/right corners sit at the diamond's vertical middle. (The points are
        // formatted to 1 decimal place, so allow for the rounding of each corner.)
        Assert.Equal((swY + neY) / 2, seY, 0);
        Assert.Equal((swY + neY) / 2, nwY, 0);
        // The top and bottom corners share the horizontal center.
        Assert.Equal(swX, neX, 1);
    }

    // --- GridLines -----------------------------------------------------------

    [Fact]
    public void GridLines_Draws_A_FourByFour_Grid()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        var lines = MapSvg.GridLines(proj, 40_000, 40_000).ToArray();

        // A 4x4 grid has 3 internal lines in each of the two isometric directions.
        Assert.Equal(6, lines.Length);
    }

    // --- BaseTransform / BasePoint -------------------------------------------

    [Fact]
    public void BaseTransform_Places_The_Symbol_On_The_Isometric_Plane()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        var t = MapSvg.BaseTransform(proj, sampler: null, 4_000, 4_000);

        // A translate to the projected point, then the isometric ground-plane matrix.
        Assert.StartsWith("translate(", t);
        Assert.Contains(MapProjection.PlaneMatrix, t);
    }

    [Fact]
    public void BasePoint_Sits_On_The_Terrain_Surface()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        // A 2x2 grid: the (1, 1) cell is 100 m high.
        var sampler = new TerrainSampler(new double[][] { new[] { 0.0, 0.0 }, new[] { 0.0, 100.0 } }, 40_000, 40_000);

        // Over the high cell the base point is lifted to the 100 m surface...
        var (x, y) = MapSvg.BasePoint(proj, sampler, 30_000, 30_000);
        var (ex, ey) = proj.Project(30_000, 30_000, 100);
        Assert.Equal(ex, x, 3);
        Assert.Equal(ey, y, 3);
        // ...while with no sampler it stays at sea level.
        var (fx, fy) = MapSvg.BasePoint(proj, null, 30_000, 30_000);
        Assert.Equal(proj.Project(30_000, 30_000, 0).Y, fy, 3);
        Assert.True(y < fy); // the surface lifts the point up on screen
    }

    // --- ScaleBarGeometry ----------------------------------------------------

    [Fact]
    public void ScaleBarGeometry_Is_Fixed_And_Tracks_The_Zoom()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        var sb = MapSvg.ScaleBarGeometry(proj);

        // A fixed screen-space position (bottom-left)...
        Assert.Equal(MapSvg.ScaleBarX, sb.X, 6);
        Assert.Equal(MapSvg.ScaleBarY, sb.Y, 6);
        // ...a comfortable bar length, and a non-empty "nice" distance label.
        Assert.InRange(sb.Length, MapSvg.ScaleBarTargetLength * 0.5, MapSvg.ScaleBarTargetLength * 1.5);
        Assert.False(string.IsNullOrEmpty(sb.Label));

        // Zooming in shrinks the represented distance (the bar still reads a round value).
        var before = sb.Label;
        proj.SetView(4.0, 0, 0);
        var after = MapSvg.ScaleBarGeometry(proj);
        Assert.NotEqual(before, after.Label);
    }

    // --- LabelFor ------------------------------------------------------------

    [Fact]
    public void LabelFor_Emits_A_ScreenSpace_Text_For_A_Labeled_Symbol()
    {
        var d = new Drawable { Px = 100, Py = 200, Size = 10, Fill = "#3b82f6", Label = "Viper 1" };
        var svg = MapSvg.LabelFor(d, labels: true)!;

        // A <text> offset from the symbol, in the symbol's color, carrying the callsign.
        Assert.StartsWith("<text", svg);
        Assert.Contains("Viper 1", svg);
        Assert.Contains("#3b82f6", svg);
        // The label sits just off the symbol (to the right and slightly below).
        Assert.Contains("x=\"111.0\"", svg); // 100 + 10*0.9 + 2
        Assert.Contains("y=\"203.0\"", svg); // 200 + 3
    }

    [Fact]
    public void LabelFor_Is_Null_When_Labels_Are_Off_Or_The_Symbol_Is_Unlabeled()
    {
        var labeled = new Drawable { Px = 100, Py = 200, Size = 10, Label = "Viper 1" };
        var unlabeled = new Drawable { Px = 100, Py = 200, Size = 10, Label = "" };

        Assert.Null(MapSvg.LabelFor(labeled, labels: false)); // toggled off
        Assert.Null(MapSvg.LabelFor(unlabeled, labels: true)); // nothing to show
    }

    // --- helpers -------------------------------------------------------------

    private static (double X, double Y) ParsePoint(string p)
    {
        var parts = p.Split(',');
        return (double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }
}

using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// Tests for <see cref="MapView"/>: the map's zoom/pan view state and the zoom/pan math the
/// viewer uses (button zoom about the center, wheel zoom about the cursor, drag pan, reset).
/// These pin the invariants that keep the map coherent while the user navigates it.
/// </summary>
public class MapViewTests
{
    // --- Reset ---------------------------------------------------------------

    [Fact]
    public void Reset_Returns_To_The_AutoFit_View()
    {
        var view = new MapView(1000);
        view.ZoomBy(3.0);
        view.PanTo(50, -30);

        view.Reset();

        Assert.Equal(1.0, view.Zoom, 6);
        Assert.Equal(0, view.PanX, 6);
        Assert.Equal(0, view.PanY, 6);
    }

    // --- ZoomBy (about the center) -------------------------------------------

    [Fact]
    public void ZoomBy_Magnifies_And_Scales_The_Pan()
    {
        var view = new MapView(1000);
        view.PanTo(50, -30);

        Assert.True(view.ZoomBy(2.0));

        // The zoom doubles and the pan scales by the same factor, so the centered world point
        // stays centered.
        Assert.Equal(2.0, view.Zoom, 6);
        Assert.Equal(100, view.PanX, 6);
        Assert.Equal(-60, view.PanY, 6);
    }

    [Fact]
    public void ZoomBy_Clamps_To_The_Zoom_Range()
    {
        var view = new MapView(1000);

        // Zooming out from the auto-fit is a no-op (clamped at MinZoom = 1).
        Assert.False(view.ZoomBy(0.5));
        Assert.Equal(MapView.MinZoom, view.Zoom, 6);

        // Repeated zoom-in clamps at MaxZoom.
        for (var i = 0; i < 20; i++) view.ZoomBy(2.0);
        Assert.Equal(MapView.MaxZoom, view.Zoom, 6);
    }

    // --- ZoomAtPoint (about the cursor) --------------------------------------

    [Fact]
    public void ZoomAtPoint_Keeps_The_Point_Under_The_Cursor_Fixed()
    {
        var view = new MapView(1000);
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        view.ApplyTo(proj);

        // Pick an arbitrary world point and find where it lands on screen (the "cursor").
        const double wx = 10_000, wy = 20_000, wz = 5_000;
        var (mx, my) = proj.Project(wx, wy, wz);

        // Zoom about that point.
        Assert.True(view.ZoomAtPoint(mx, my, 2.0));

        // Re-apply to a fresh projection: the same world point must land on the same screen
        // point (the point under the cursor stays put).
        var proj2 = new MapProjection(40_000, 40_000, view: 1000);
        view.ApplyTo(proj2);
        var (nx, ny) = proj2.Project(wx, wy, wz);
        Assert.Equal(mx, nx, 3);
        Assert.Equal(my, ny, 3);
    }

    [Fact]
    public void ZoomAtPoint_At_The_Center_Leaves_The_Pan_Zero()
    {
        // Zooming about the view center is the button-zoom: with no pan the pan stays zero.
        var view = new MapView(1000);
        var c = 1000 / 2;

        Assert.True(view.ZoomAtPoint(c, c, 2.0));

        Assert.Equal(2.0, view.Zoom, 6);
        Assert.Equal(0, view.PanX, 6);
        Assert.Equal(0, view.PanY, 6);
    }

    // --- Pan -----------------------------------------------------------------

    [Fact]
    public void PanBy_Shifts_The_Pan_By_The_Delta()
    {
        var view = new MapView(1000);
        view.PanTo(10, 20);
        view.PanBy(5, -5);

        Assert.Equal(15, view.PanX, 6);
        Assert.Equal(15, view.PanY, 6);
    }

    [Fact]
    public void PanTo_Sets_The_Pan_Absolutely()
    {
        var view = new MapView(1000);
        view.PanTo(10, 20);
        view.PanTo(50, -30);

        Assert.Equal(50, view.PanX, 6);
        Assert.Equal(-30, view.PanY, 6);
    }

    // --- ApplyTo -------------------------------------------------------------

    [Fact]
    public void ApplyTo_Sets_The_Projections_View()
    {
        var view = new MapView(1000);
        view.ZoomBy(2.5);
        view.PanTo(40, -25);

        var proj = new MapProjection(40_000, 40_000, view: 1000);
        view.ApplyTo(proj);

        Assert.Equal(view.Zoom, proj.Zoom, 6);
        Assert.Equal(view.PanX, proj.PanX, 6);
        Assert.Equal(view.PanY, proj.PanY, 6);
    }
}

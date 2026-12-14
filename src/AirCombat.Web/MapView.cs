namespace AirCombat.Web;

/// <summary>
/// The map's zoom/pan view state: a zoom factor (1 = the whole battle fits) and a pan offset
/// in view units. The projection carries these (see <see cref="MapProjection.SetView"/>); this
/// class owns the state and the zoom/pan math, so it is unit-testable without a browser. The
/// <c>BattleViewer</c> component keeps only the mouse-drag bookkeeping and the JS-interop
/// calls, and delegates the actual view math here.
/// </summary>
public sealed class MapView
{
    /// <summary>The zoom range (the terminal allows 1x-16x).</summary>
    public const double MinZoom = 1.0, MaxZoom = 16.0;

    private readonly double _viewCenter;

    /// <summary>The current zoom factor (1 = the whole battle fits; &gt;1 magnifies).</summary>
    public double Zoom { get; private set; } = 1.0;

    /// <summary>The current pan offset in view units (x).</summary>
    public double PanX { get; private set; }

    /// <summary>The current pan offset in view units (y).</summary>
    public double PanY { get; private set; }

    /// <param name="view">The viewBox edge length (SVG user units); the zoom is about its center.</param>
    public MapView(double view = 1000) => _viewCenter = view / 2;

    /// <summary>Apply the current zoom/pan to the projection.</summary>
    public void ApplyTo(MapProjection proj) => proj.SetView(Zoom, PanX, PanY);

    /// <summary>Reset to the auto-fit view (zoom 1, no pan).</summary>
    public void Reset()
    {
        Zoom = 1.0;
        PanX = PanY = 0;
    }

    /// <summary>
    /// Multiply the zoom by <paramref name="factor"/> (clamped to <see cref="MinZoom"/>-
    /// <see cref="MaxZoom"/>), keeping the view center fixed. The pan scales by the same
    /// factor so the centered world point stays centered. Returns true if the view changed.
    /// </summary>
    public bool ZoomBy(double factor)
    {
        var newZoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        if (newZoom == Zoom) return false;
        var r = newZoom / Zoom;
        PanX *= r;
        PanY *= r;
        Zoom = newZoom;
        return true;
    }

    /// <summary>
    /// Zoom by <paramref name="factor"/> (clamped) about the point (<paramref name="mx"/>,
    /// <paramref name="my"/>) in view units: that point stays put while the zoom changes
    /// (the mouse-wheel zoom). Returns true if the view changed.
    /// </summary>
    public bool ZoomAtPoint(double mx, double my, double factor)
    {
        var newZoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        if (newZoom == Zoom) return false;
        var r = newZoom / Zoom;
        PanX += (mx - _viewCenter - PanX) * (1 - r);
        PanY += (my - _viewCenter - PanY) * (1 - r);
        Zoom = newZoom;
        return true;
    }

    /// <summary>Shift the pan by a view-unit delta (a mouse drag).</summary>
    public void PanBy(double dx, double dy)
    {
        PanX += dx;
        PanY += dy;
    }

    /// <summary>Set the pan to an absolute view-unit offset (a drag computed from its start).</summary>
    public void PanTo(double panX, double panY)
    {
        PanX = panX;
        PanY = panY;
    }
}

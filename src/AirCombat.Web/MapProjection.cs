using System.Globalization;

namespace AirCombat.Web;

/// <summary>
/// Projects local world coordinates (meters; +X east, +Y north, +Z up) into the square SVG
/// viewBox with a classic isometric projection: the ground plane appears as a diamond
/// (north up-left, east up-right) and altitude lifts entities straight up on screen. The
/// whole battle volume (the map footprint up to an altitude ceiling) is fit uniformly into
/// the view, so nothing clips. Pure math with no rendering, so the projection is
/// unit-testable.
/// </summary>
public sealed class MapProjection
{
    /// <summary>cos(30°) — the isometric axis ratio (the √3:1 diamond of true isometric).</summary>
    public const double Cos30 = 0.8660254;

    /// <summary>sin(30°) = 0.5 — the isometric axis ratio.</summary>
    public const double Sin30 = 0.5;

    /// <summary>
    /// The SVG matrix that maps world-plane offsets (east, north) to screen offsets, without
    /// the meter scale (the scale is already in the projected coordinates). Shapes drawn
    /// inside a group with this matrix appear lying on the tilted ground plane: a circle
    /// becomes the correct ellipse, a square a diamond.
    /// </summary>
    public const string PlaneMatrix = "matrix(0.8660254, -0.5, -0.8660254, -0.5, 0, 0)";

    // T3.4(f): view transforms are SVG attributes — format in the invariant culture so a
    // comma-decimal browser renders the same numbers.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The viewBox edge length (SVG user units).</summary>
    public double View { get; }

    /// <summary>Map width (meters, along X / east).</summary>
    public double MapWidth { get; }

    /// <summary>Map depth (meters, along Y / north).</summary>
    public double MapDepth { get; }

    /// <summary>The altitude ceiling (meters) included in the fit.</summary>
    public double AltitudeCeiling { get; }

    private readonly double _scale, _offX, _offY;
    private double _zoom = 1.0;
    private double _panX, _panY; // view units

    public MapProjection(double mapWidth, double mapDepth, double altitudeCeiling = 16_000, double view = 1000)
    {
        View = view;
        MapWidth = mapWidth;
        MapDepth = mapDepth;
        AltitudeCeiling = altitudeCeiling;

        // Raw isometric projection (before the fit):
        //   sx' = (x - y) * cos30
        //   sy' = -(x + y) * sin30 - z
        // Bounding box of the volume [0,W] x [0,D] x [0,H] under that map:
        var minSx = -mapDepth * Cos30;
        var maxSx = mapWidth * Cos30;
        var minSy = -(mapWidth + mapDepth) * Sin30 - altitudeCeiling;
        var maxSy = 0;
        var width = maxSx - minSx;
        var height = maxSy - minSy;

        // Fit uniformly with a small margin, centered in the view.
        const double margin = 0.96;
        _scale = Math.Min(view * margin / width, view * margin / height);
        _offX = (view - width * _scale) / 2 - minSx * _scale;
        _offY = (view - height * _scale) / 2 - minSy * _scale;
    }

    /// <summary>The current zoom factor (1 = the whole battle fits the view; &gt;1 magnifies).</summary>
    public double Zoom => _zoom;

    /// <summary>The current pan offset in view units (x).</summary>
    public double PanX => _panX;

    /// <summary>The current pan offset in view units (y).</summary>
    public double PanY => _panY;

    /// <summary>
    /// Set the view: a <paramref name="zoom"/> factor (1 = the whole battle fits; &gt;1 magnifies)
    /// and a <paramref name="panX"/>/<paramref name="panY"/> offset in view units. At zoom 1
    /// with no pan this reproduces the auto-fit exactly.
    /// </summary>
    public void SetView(double zoom, double panX, double panY)
    {
        _zoom = zoom;
        _panX = panX;
        _panY = panY;
    }

    /// <summary>
    /// Project a world point (meters) to an SVG (x, y) coordinate, applying the current
    /// zoom/pan. The zoom is about the view center; the pan is a view-unit offset.
    /// </summary>
    public (double X, double Y) Project(double x, double y, double z = 0)
    {
        var (bx, by) = ProjectBase(x, y, z);
        var c = View / 2;
        return (c + (bx - c) * _zoom + _panX, c + (by - c) * _zoom + _panY);
    }

    /// <summary>
    /// Project a world point (meters) to an SVG (x, y) coordinate using only the auto-fit
    /// (no zoom/pan). Used for the static terrain fragment, which the view then pans/zooms
    /// with <see cref="ViewTransform"/> instead of rebuilding.
    /// </summary>
    public (double X, double Y) ProjectBase(double x, double y, double z = 0)
    {
        var sx = (x - y) * Cos30;
        var sy = -(x + y) * Sin30 - z;
        return (_offX + sx * _scale, _offY + sy * _scale);
    }

    /// <summary>
    /// The SVG transform that maps auto-fit (base) coordinates to the current view (zoom/pan).
    /// Applied to the static terrain fragment so it pans/zooms without being rebuilt. It is
    /// exactly the view part of <see cref="Project"/>, so the transformed terrain and the
    /// re-projected entities land on the same points.
    /// </summary>
    public string ViewTransform =>
        $"translate({_panX.ToString("F1", Inv)},{_panY.ToString("F1", Inv)}) translate({(View / 2).ToString("F1", Inv)},{(View / 2).ToString("F1", Inv)}) " +
        $"scale({_zoom.ToString("F4", Inv)}) translate({(-View / 2).ToString("F1", Inv)},{(-View / 2).ToString("F1", Inv)})";

    /// <summary>
    /// SVG view units per meter of ground-plane distance along an isometric axis (east or
    /// north), at the current zoom. Both axes are foreshortened to exactly 1.0 raw unit per
    /// meter, so this is just the fit scale times the zoom.
    /// </summary>
    public double ViewUnitsPerMeter => _scale * _zoom;

    /// <summary>
    /// The inverse of <see cref="Project"/> on the ground plane: a view (SVG user-space)
    /// point maps back to the world (x, y) meters it sits over, undoing the current
    /// zoom/pan. This is what lets the scenario editor turn a mouse position into a map
    /// placement (drag a unit to where the cursor is). Altitude is not invertible from a
    /// single 2D point (the isometric projection lifts z straight up, so a screen column
    /// holds every altitude), so this recovers the ground-plane position only — which is
    /// exactly what placement needs.
    /// </summary>
    public (double X, double Y) Unproject(double viewX, double viewY)
    {
        // Undo the view (zoom about the center, then pan) to get the auto-fit base point.
        var c = View / 2;
        var bx = (viewX - _panX - c) / _zoom + c;
        var by = (viewY - _panY - c) / _zoom + c;

        // Undo the fit (offset, then scale) to get the raw isometric coordinates.
        var sx = (bx - _offX) / _scale;
        var sy = (by - _offY) / _scale;

        // Invert the isometric map (z = 0): sx = (x - y)·cos30, sy = -(x + y)·sin30.
        var d = sx / Cos30;      // x - y
        var s = -sy / Sin30;     // x + y
        return ((s + d) / 2, (s - d) / 2);
    }
}

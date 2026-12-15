using System.Globalization;
using AirCombat.Frontend.Shared;

namespace AirCombat.Web;

/// <summary>
/// The pure SVG string helpers for the map view: the shapes (the aircraft dart, the wreck X),
/// the ground diamond + grid, the base placement, the scale bar, and the callsign labels. All
/// of these are deterministic functions of the projection / frame / drawable, so they are
/// unit-testable without a browser. The <c>BattleViewer</c> component only wraps the results
/// in markup (the geometry and color rules live here, not in the razor).
/// All numbers are formatted in the invariant culture (T3.4(f)): the SVG is rendered in the
/// user's browser, whose culture may be comma-decimal, where "123,4" would parse as two
/// coordinates and silently break the geometry.
/// </summary>
public static class MapSvg
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    /// <summary>The target on-screen length of the scale bar (viewBox units).</summary>
    public const double ScaleBarTargetLength = 120;

    /// <summary>The scale bar's fixed position (bottom-left of the viewBox).</summary>
    public const double ScaleBarX = 40, ScaleBarY = 950;

    /// <summary>Format a battle time (seconds) as <c>mm:ss</c>.</summary>
    public static string FormatTime(double t)
    {
        var ts = TimeSpan.FromSeconds(t);
        return $"{((int)ts.TotalMinutes).ToString("00", Inv)}:{ts.Seconds.ToString("00", Inv)}";
    }

    /// <summary>
    /// A "dart" in world-plane coordinates (nose = north, +Y), centered on the origin. The
    /// isometric plane matrix (in the group transform) foreshortens it onto the tilted plane.
    /// </summary>
    public static string AircraftPoints(double s) =>
        $"0,{s.ToString("F1", Inv)} {(-0.7 * s).ToString("F1", Inv)},{(-0.5 * s).ToString("F1", Inv)} 0,{(-0.3 * s).ToString("F1", Inv)} {(0.7 * s).ToString("F1", Inv)},{(-0.5 * s).ToString("F1", Inv)}";

    /// <summary>An "X" crash marker in world-plane coordinates, centered on the origin.</summary>
    public static string WreckPath(double s) =>
        $"M {(-s).ToString("F1", Inv)},{(-s).ToString("F1", Inv)} L {s.ToString("F1", Inv)},{s.ToString("F1", Inv)} M {(-s).ToString("F1", Inv)},{s.ToString("F1", Inv)} L {s.ToString("F1", Inv)},{(-s).ToString("F1", Inv)}";

    /// <summary>The map footprint (z = 0) as an SVG points string - the isometric diamond.</summary>
    public static string MapDiamondPoints(MapProjection proj, double w, double d)
    {
        var p0 = proj.Project(0, 0, 0);
        var p1 = proj.Project(w, 0, 0);
        var p2 = proj.Project(w, d, 0);
        var p3 = proj.Project(0, d, 0);
        return $"{p0.X.ToString("F1", Inv)},{p0.Y.ToString("F1", Inv)} {p1.X.ToString("F1", Inv)},{p1.Y.ToString("F1", Inv)} {p2.X.ToString("F1", Inv)},{p2.Y.ToString("F1", Inv)} {p3.X.ToString("F1", Inv)},{p3.Y.ToString("F1", Inv)}";
    }

    /// <summary>Faint grid lines across the ground diamond (a 4x4 grid).</summary>
    public static IEnumerable<(double X1, double Y1, double X2, double Y2)> GridLines(MapProjection proj, double w, double d)
    {
        for (var i = 1; i < 4; i++)
        {
            var a = proj.Project(0, d * i / 4, 0);
            var b = proj.Project(w, d * i / 4, 0);
            yield return (a.X, a.Y, b.X, b.Y);
            var c = proj.Project(w * i / 4, 0, 0);
            var e = proj.Project(w * i / 4, d, 0);
            yield return (c.X, c.Y, e.X, e.Y);
        }
    }

    /// <summary>The SVG transform that places a ground-level symbol (the isometric plane matrix).</summary>
    public static string BaseTransform(MapProjection proj, TerrainSampler? sampler, double x, double y)
    {
        var z = sampler?.HeightAt(x, y) ?? 0;
        var (px, py) = proj.Project(x, y, z);
        return $"translate({px.ToString("F1", Inv)},{py.ToString("F1", Inv)}) {MapProjection.PlaneMatrix}";
    }

    /// <summary>The projected screen position of a ground point (on the terrain surface).</summary>
    public static (double X, double Y) BasePoint(MapProjection proj, TerrainSampler? sampler, double x, double y)
    {
        var z = sampler?.HeightAt(x, y) ?? 0;
        return proj.Project(x, y, z);
    }

    /// <summary>
    /// The scale bar geometry: a fixed position (bottom-left of the viewBox) and a length +
    /// label for a "nice" round distance at the current zoom. Screen-space (not transformed),
    /// so it stays put while the map pans/zooms.
    /// </summary>
    public static (double X, double Y, double Length, string Label) ScaleBarGeometry(MapProjection proj)
    {
        var (meters, length) = ScaleBar.Choose(proj.ViewUnitsPerMeter, ScaleBarTargetLength);
        return (ScaleBarX, ScaleBarY, length, ScaleBar.FormatDistance(meters));
    }

    /// <summary>
    /// The callsign label as raw SVG: a screen-space <c>&lt;text&gt;</c> offset from the
    /// symbol (never sheared by the isometric plane matrix). Null when labels are toggled off
    /// or the symbol is unlabeled.
    /// </summary>
    public static string? LabelFor(Drawable d, bool labels) =>
        labels && d.Label.Length > 0
            ? $"<text x=\"{(d.Px + d.Size * 0.9 + 2).ToString("F1", Inv)}\" y=\"{(d.Py + 3).ToString("F1", Inv)}\" class=\"label\" fill=\"{d.Fill}\">{d.Label}</text>"
            : null;
}

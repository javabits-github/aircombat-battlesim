using System.Globalization;
using AirCombat.Frontend.Shared;

namespace AirCombat.Web;

/// <summary>
/// Builds the terrain surface as a static SVG fragment: one elevation-shaded quad per grid
/// cell, plus the map outline traced along the surface. Pure (no rendering-tree, no sim
/// access) so the geometry and the color ramp are unit-testable. The view wraps the result
/// in a <c>MarkupString</c> and renders it once per battle (the terrain is static, so there
/// is no per-frame DOM churn). A null grid (a flat map) yields null - the view then draws
/// the flat ground diamond.
/// </summary>
public static class TerrainSurface
{
    // T3.4(f): the point coordinates are SVG attributes - invariant culture, so a
    // comma-decimal browser renders the same geometry.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The elevation color for a height (meters): sea, then the ramp above. The ramp
    /// itself lives in the shared library (<see cref="TerrainPalette"/> - W4 lifted it here
    /// from this viewer so the 3D cockpit view colors its terrain mesh with the exact same
    /// stops); this formats it into an SVG fill, byte-identical to the original output.</summary>
    public static string TerrainColor(double h)
    {
        var (r, g, b) = TerrainPalette.ColorAt(h);
        return $"rgb({r},{g},{b})";
    }

    /// <summary>
    /// Build the terrain surface SVG for a <paramref name="grid"/> (<c>[y][x]</c>, row 0 =
    /// south) tiling a <paramref name="width"/> x <paramref name="depth"/> map, projected by
    /// <paramref name="proj"/>. Returns null for a null (flat) grid.
    /// </summary>
    public static string? Build(MapProjection proj, double[][]? grid, double width, double depth)
    {
        if (grid is null) return null;

        var sampler = new TerrainSampler(grid, width, depth);
        var n = grid.Length;
        var cellW = width / n;
        var cellD = depth / n;

        // Project the (n+1) x (n+1) corner vertices; each sits at the terrain height.
        var vx = new double[(n + 1) * (n + 1)];
        var vy = new double[(n + 1) * (n + 1)];
        for (var r = 0; r <= n; r++)
        {
            for (var c = 0; c <= n; c++)
            {
                var x = c * cellW;
                var y = r * cellD;
                // ProjectBase (auto-fit only): the fragment is static and the view pans/zooms
                // it with MapProjection.ViewTransform, so it must not bake in the zoom/pan.
                var (px, py) = proj.ProjectBase(x, y, sampler.HeightAt(x, y));
                vx[r * (n + 1) + c] = px;
                vy[r * (n + 1) + c] = py;
            }
        }

        // One quad per cell, colored by the elevation at its center (the cell's own grid
        // value - the bilinear surface height at the quad's center).
        var quads = new List<string>(n * n);
        for (var r = 0; r < n; r++)
        {
            for (var c = 0; c < n; c++)
            {
                var h = grid[r][c];
                var i = r * (n + 1) + c;
                var pts = $"{vx[i].ToString("F1", Inv)},{vy[i].ToString("F1", Inv)} {vx[i + 1].ToString("F1", Inv)},{vy[i + 1].ToString("F1", Inv)} " +
                          $"{vx[i + n + 2].ToString("F1", Inv)},{vy[i + n + 2].ToString("F1", Inv)} {vx[i + n + 1].ToString("F1", Inv)},{vy[i + n + 1].ToString("F1", Inv)}";
                quads.Add($"<polygon points=\"{pts}\" fill=\"{TerrainColor(h)}\" />");
            }
        }

        // Painter's algorithm: the far corner (large x + y, high on screen) first, the near
        // corner last, so nearer cells overdraw farther ones.
        var order = new List<(int Key, string Svg)>(quads.Count);
        for (var r = 0; r < n; r++)
            for (var c = 0; c < n; c++)
                order.Add((c + r, quads[r * n + c]));
        order.Sort((a, b) => b.Key.CompareTo(a.Key));

        // The map outline, traced along the terrain surface (the z=0 diamond no longer
        // matches the silhouette once the ground rises).
        var edges = new List<string>();
        for (var e = 0; e < 4; e++)
        {
            var pts = new List<string>((n + 1) * 12);
            for (var i = 0; i <= n; i++)
            {
                var (x, y) = e switch
                {
                    0 => (i * cellW, 0),
                    1 => (width, i * cellD),
                    2 => ((n - i) * cellW, depth),
                    _ => (0, (n - i) * cellD),
                };
                var (px, py) = proj.ProjectBase(x, y, sampler.HeightAt(x, y));
                pts.Add($"{px.ToString("F1", Inv)},{py.ToString("F1", Inv)}");
            }
            edges.Add($"<polyline points=\"{string.Join(' ', pts)}\" class=\"map-border\" fill=\"none\" />");
        }

        return string.Concat(order.Select(q => q.Svg)) + string.Concat(edges);
    }
}

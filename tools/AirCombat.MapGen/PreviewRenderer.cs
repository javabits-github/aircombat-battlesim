using System.Globalization;
using System.Text;

namespace AirCombat.MapGen;

/// <summary>
/// Renders a sampled elevation grid as a top-down, elevation-shaded SVG preview — the same
/// sea/lowland/peak color ramp the web viewer uses, so the preview matches what the terrain
/// will look like in battle. Pure (no I/O) so the geometry and the ramp are unit-testable.
/// A top-down view (not the sim's isometric) is used because it is the clearest way to
/// eyeball a coastline and the peak layout before committing a map.
/// </summary>
public static class PreviewRenderer
{
    // The elevation color ramp: (height, r, g, b) stops — duplicated from the web viewer's
    // TerrainSurface so the preview matches the in-battle terrain shading.
    private static readonly (double H, int R, int G, int B)[] ColorStops =
    {
        (0, 0x0e, 0x18, 0x30),    // sea
        (1, 0x2d, 0x4a, 0x35),    // lowland
        (300, 0x5a, 0x52, 0x38),  // mid
        (800, 0x7a, 0x72, 0x68),  // high
        (1500, 0xc9, 0xc9, 0xc2), // peak
    };

    /// <summary>The elevation color for a height (meters): sea, then the ramp above.</summary>
    public static string TerrainColor(double h)
    {
        if (h <= 0) return "rgb(14,24,48)";
        var last = ColorStops[^1];
        if (h >= last.H) return $"rgb({last.R},{last.G},{last.B})";
        for (var i = 0; i < ColorStops.Length - 1; i++)
        {
            var (h0, r0, g0, b0) = ColorStops[i];
            var (h1, r1, g1, b1) = ColorStops[i + 1];
            if (h <= h1)
            {
                var t = (h - h0) / (h1 - h0);
                return $"rgb({(int)(r0 + (r1 - r0) * t)},{(int)(g0 + (g1 - g0) * t)},{(int)(b0 + (b1 - b0) * t)})";
            }
        }
        return $"rgb({last.R},{last.G},{last.B})";
    }

    /// <summary>
    /// Render a <c>[y][x]</c> elevation grid (row 0 = south) as a top-down SVG: one shaded
    /// rect per cell, a title (name + origin + size), and a scale bar. Row 0 (south) is
    /// drawn at the bottom, matching the sim's orientation.
    /// </summary>
    public static string RenderSvg(double[][] grid, string name, double sizeMeters, double originLat, double originLon)
    {
        var n = grid.Length;
        const int canvas = 800;
        const int margin = 20;
        const int titleTop = 60; // where the terrain starts (leaves room for the title)
        var cell = canvas / (double)n;
        var width = canvas + 2 * margin;
        var height = titleTop + canvas + 60;

        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 ")
          .Append(width).Append(' ').Append(height)
          .Append("\" font-family=\"sans-serif\">\n");
        sb.Append("<rect x=\"0\" y=\"0\" width=\"").Append(width)
          .Append("\" height=\"").Append(height).Append("\" fill=\"#0a0f1a\" />\n");

        // Title + origin/size subtitle.
        sb.Append("<text x=\"").Append(margin).Append("\" y=\"28\" fill=\"#e8e8e8\" font-size=\"20\">")
          .Append(Escape(name)).Append("</text>\n");
        sb.Append("<text x=\"").Append(margin).Append("\" y=\"48\" fill=\"#8899aa\" font-size=\"13\">")
          .Append(originLat.ToString("0.####", CultureInfo.InvariantCulture)).Append("°N, ")
          .Append(originLon.ToString("0.####", CultureInfo.InvariantCulture)).Append("°E — ")
          .Append((sizeMeters / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)).Append(" km")
          .Append("</text>\n");

        // Terrain cells: one rect per grid cell, colored by its elevation. Row 0 = south =
        // the bottom of the image. A 0.5 px overlap hides anti-aliasing seams between cells.
        for (var r = 0; r < n; r++)
        {
            for (var c = 0; c < n; c++)
            {
                var x = margin + c * cell;
                var y = titleTop + (n - 1 - r) * cell;
                sb.Append("<rect x=\"").Append(x.ToString("0.##", CultureInfo.InvariantCulture))
                  .Append("\" y=\"").Append(y.ToString("0.##", CultureInfo.InvariantCulture))
                  .Append("\" width=\"").Append((cell + 0.5).ToString("0.##", CultureInfo.InvariantCulture))
                  .Append("\" height=\"").Append((cell + 0.5).ToString("0.##", CultureInfo.InvariantCulture))
                  .Append("\" fill=\"").Append(TerrainColor(grid[r][c])).Append("\" />\n");
            }
        }

        // Scale bar (10% of the map width) below the terrain.
        var barLen = canvas * 0.10;
        var barY = titleTop + canvas + 25;
        sb.Append("<line x1=\"").Append(margin).Append("\" y1=\"").Append(barY)
          .Append("\" x2=\"").Append(margin + barLen).Append("\" y2=\"").Append(barY)
          .Append("\" stroke=\"#e8e8e8\" stroke-width=\"2\" />\n");
        sb.Append("<text x=\"").Append(margin + barLen / 2).Append("\" y=\"").Append(barY + 18)
          .Append("\" fill=\"#8899aa\" font-size=\"13\" text-anchor=\"middle\">")
          .Append((sizeMeters * 0.10 / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)).Append(" km")
          .Append("</text>\n");

        sb.Append("</svg>\n");
        return sb.ToString();
    }

    /// <summary>Escape a string for safe inclusion in SVG text content.</summary>
    private static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}

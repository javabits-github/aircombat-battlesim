namespace AirCombat.Frontend.Shared;

/// <summary>
/// The elevation color ramp (W4 - lifted from the web viewer's <c>TerrainSurface</c> per
/// <c>frontend-shared-core.md</c>): one absolute color per terrain height, so a real map shows
/// snow on high peaks and green in the lowlands and the 0 -&gt; 1 m sea/land step makes the
/// coastline a sharp edge. Both frontends color their terrain with the same ramp (the web
/// viewer formats it into SVG fills; the 3D view feeds it to vertex colors), so the two
/// renderings never drift apart.
///
/// <para>The ramp is absolute (not height-relative): the stops are fixed elevations, and the
/// interpolation truncates toward zero - the web viewer's original arithmetic, pinned by its
/// tests, kept byte-identical here.</para>
/// </summary>
public static class TerrainPalette
{
    // The elevation color stops: (height, r, g, b). Lifted verbatim from the web viewer's
    // TerrainSurface (absolute heights; the 0->1 m step keeps the coastline sharp).
    private static readonly (double H, int R, int G, int B)[] ColorStops =
    {
        (0, 0x0e, 0x18, 0x30),    // sea
        (1, 0x2d, 0x4a, 0x35),    // lowland
        (300, 0x5a, 0x52, 0x38),  // mid
        (800, 0x7a, 0x72, 0x68),  // high
        (1500, 0xc9, 0xc9, 0xc2), // peak
    };

    /// <summary>The sea color (heights at or below 0 m - the ramp's first stop).</summary>
    public static (byte R, byte G, byte B) Sea => ((byte)0x0e, (byte)0x18, (byte)0x30);

    /// <summary>The peak color (the ramp's last stop, at or above its top elevation).</summary>
    public static (byte R, byte G, byte B) Peak => ((byte)0xc9, (byte)0xc9, (byte)0xc2);

    /// <summary>
    /// The terrain color for a height (meters): sea at or below 0 m, the ramp above it, the
    /// peak color at or above the top stop. NaN falls through the ramp to the peak color (the
    /// web viewer's original behavior - kept, not tightened, so the lift stays a move).
    /// </summary>
    public static (byte R, byte G, byte B) ColorAt(double h)
    {
        if (h <= 0)
        {
            return Sea;
        }

        var last = ColorStops[^1];
        if (h >= last.H)
        {
            return ((byte)last.R, (byte)last.G, (byte)last.B);
        }

        for (var i = 0; i < ColorStops.Length - 1; i++)
        {
            var (h0, r0, g0, b0) = ColorStops[i];
            var (h1, r1, g1, b1) = ColorStops[i + 1];
            if (h <= h1)
            {
                var t = (h - h0) / (h1 - h0);
                return ((byte)(int)(r0 + (r1 - r0) * t),
                        (byte)(int)(g0 + (g1 - g0) * t),
                        (byte)(int)(b0 + (b1 - b0) * t));
            }
        }

        return ((byte)last.R, (byte)last.G, (byte)last.B);
    }
}

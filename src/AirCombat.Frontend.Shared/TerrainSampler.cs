namespace AirCombat.Frontend.Shared;

/// <summary>
/// Bilinearly samples a terrain elevation grid at an arbitrary world position (W4 - the web
/// viewer's terrain math lifted into the shared library per <c>frontend-shared-core.md</c>:
/// both cockpit frontends - and the map browser - sample the map's grid the same way). The
/// grid is <c>[y][x]</c> (row 0 = south) and tiles the map <c>[0, width] x [0, depth]</c>,
/// with each cell's value at its center - the same convention the core's
/// <see cref="AirCombat.Core.HeightmapTerrain"/> uses. Used to place ground-level symbols
/// (bases, altitude drop lines) on the terrain surface rather than the flat plane, and - in
/// the 3D view - to shape the ground mesh.
///
/// <para>A battle's own terrain is the authoritative sampler (<see cref="AirCombat.Core.ITerrain"/>
/// - the sim's ground model); this class serves the front-ends that carry the raw grid (the
/// map JSON's <c>grid</c> field, the editor, the browser) and sample it directly.</para>
/// </summary>
public sealed class TerrainSampler
{
    private readonly double[][] _grid;
    private readonly double _width, _depth;
    private readonly int _n;

    public TerrainSampler(double[][] grid, double width, double depth)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Length == 0)
        {
            throw new ArgumentException("the grid must have at least one row.", nameof(grid));
        }

        _grid = grid;
        _width = width;
        _depth = depth;
        _n = grid.Length;
    }

    /// <summary>Ground elevation (meters) at a world position (meters).</summary>
    public double HeightAt(double x, double y)
    {
        var gx = x * _n / _width - 0.5;
        var gy = y * _n / _depth - 0.5;
        var x0 = (int)Math.Floor(gx);
        var y0 = (int)Math.Floor(gy);
        var tx = Math.Clamp(gx - x0, 0, 1);
        var ty = Math.Clamp(gy - y0, 0, 1);

        double At(int cy, int cx)
        {
            cy = Math.Clamp(cy, 0, _n - 1);
            cx = Math.Clamp(cx, 0, _n - 1);
            return _grid[cy][cx];
        }

        return At(y0, x0) * (1 - tx) * (1 - ty)
             + At(y0, x0 + 1) * tx * (1 - ty)
             + At(y0 + 1, x0) * (1 - tx) * ty
             + At(y0 + 1, x0 + 1) * tx * ty;
    }
}

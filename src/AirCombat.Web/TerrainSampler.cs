namespace AirCombat.Web;

/// <summary>
/// Bilinearly samples a terrain elevation grid (<see cref="FrameData.TerrainGrid"/>) at an
/// arbitrary world position. The grid is <c>[y][x]</c> (row 0 = south) and tiles the map
/// <c>[0, width] x [0, depth]</c>, with each cell's value at its center - the same
/// convention the core's <c>HeightmapTerrain</c> uses. Used to place ground-level symbols
/// (bases, altitude drop lines) on the terrain surface rather than the flat plane.
/// </summary>
public sealed class TerrainSampler
{
    private readonly double[][] _grid;
    private readonly double _width, _depth;
    private readonly int _n;

    public TerrainSampler(double[][] grid, double width, double depth)
    {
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

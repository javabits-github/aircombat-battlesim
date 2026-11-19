using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Ground elevation model for a map. Data-driven so maps can carry terrain; the
/// prototype ships a flat map, but a loaded map can supply real elevation.
/// </summary>
public interface ITerrain
{
    /// <summary>Ground height (meters) at a horizontal position.</summary>
    double HeightAt(double x, double y);
}

/// <summary>Flat ground at sea level.</summary>
public sealed class FlatTerrain : ITerrain
{
    /// <summary>Shared singleton — flat terrain is stateless.</summary>
    public static readonly FlatTerrain Instance = new();
    /// <summary>Always 0 (sea level).</summary>
    public double HeightAt(double x, double y) => 0;
}

/// <summary>
/// A heightmap terrain sampled bilinearly from a grid of elevation values.
/// Loaded maps can describe terrain this way.
/// </summary>
public sealed class HeightmapTerrain : ITerrain
{
    private readonly double[,] _heights;
    private readonly double _originX, _originY, _cellSize;

    /// <param name="heights">
    /// Elevation grid in meters, indexed <c>[y][x]</c> (first index = row = y, second =
    /// column = x) — the normal convention for a 2-D grid. <see cref="MapLoader"/> fills
    /// it this way from the JSON <c>grid</c> (rows = y, columns = x).
    /// </param>
    /// <param name="originX">World X of grid cell (0,0).</param>
    /// <param name="originY">World Y of grid cell (0,0).</param>
    /// <param name="cellSize">Cell size in meters (square cells). Must be &gt; 0.</param>
    public HeightmapTerrain(double[,] heights, double originX, double originY, double cellSize)
    {
        // X6: validate the data so a hand-written map can't produce NaN/Infinity.
        if (heights is null || heights.GetLength(0) == 0 || heights.GetLength(1) == 0)
            throw new ArgumentException("heights must be a non-empty [y][x] grid", nameof(heights));
        if (cellSize <= 0)
            throw new ArgumentException($"cellSize must be positive, got {cellSize}", nameof(cellSize));

        _heights = heights;
        _originX = originX;
        _originY = originY;
        _cellSize = cellSize;
    }

    /// <summary>Ground height (meters) at a world position, bilinearly sampled from the grid.</summary>
    public double HeightAt(double x, double y)
    {
        var gx = (x - _originX) / _cellSize - 0.5;
        var gy = (y - _originY) / _cellSize - 0.5;
        var x0 = (int)Math.Floor(gx);
        var y0 = (int)Math.Floor(gy);
        var tx = MathUtil.Clamp(gx - x0, 0, 1);
        var ty = MathUtil.Clamp(gy - y0, 0, 1);

        // The grid is [y][x]: the first index is the y cell, the second the x cell.
        // (X1: this was transposed — x indexed the rows and y the columns — so a
        // [y][x] grid from MapLoader was read rotated 90°.)
        double At(int cy, int cx)
        {
            cy = (int)MathUtil.Clamp(cy, 0, _heights.GetLength(0) - 1);
            cx = (int)MathUtil.Clamp(cx, 0, _heights.GetLength(1) - 1);
            return _heights[cy, cx];
        }

        var h00 = At(y0, x0) * (1 - tx) * (1 - ty);
        var h10 = At(y0, x0 + 1) * tx * (1 - ty);
        var h01 = At(y0 + 1, x0) * (1 - tx) * ty;
        var h11 = At(y0 + 1, x0 + 1) * tx * ty;
        return h00 + h10 + h01 + h11;
    }
}

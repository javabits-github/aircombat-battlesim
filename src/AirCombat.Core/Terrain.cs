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
    public static readonly FlatTerrain Instance = new();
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

    /// <param name="heights">Row-major elevation grid (meters).</param>
    /// <param name="originX">World X of grid cell (0,0).</param>
    /// <param name="originY">World Y of grid cell (0,0).</param>
    /// <param name="cellSize">Cell size in meters (square cells).</param>
    public HeightmapTerrain(double[,] heights, double originX, double originY, double cellSize)
    {
        _heights = heights;
        _originX = originX;
        _originY = originY;
        _cellSize = cellSize;
    }

    public double HeightAt(double x, double y)
    {
        var gx = (x - _originX) / _cellSize - 0.5;
        var gy = (y - _originY) / _cellSize - 0.5;
        var x0 = (int)Math.Floor(gx);
        var y0 = (int)Math.Floor(gy);
        var tx = MathUtil.Clamp(gx - x0, 0, 1);
        var ty = MathUtil.Clamp(gy - y0, 0, 1);

        double At(int cx, int cy)
        {
            cx = (int)MathUtil.Clamp(cx, 0, _heights.GetLength(0) - 1);
            cy = (int)MathUtil.Clamp(cy, 0, _heights.GetLength(1) - 1);
            return _heights[cx, cy];
        }

        var h00 = At(x0, y0) * (1 - tx) * (1 - ty);
        var h10 = At(x0 + 1, y0) * tx * (1 - ty);
        var h01 = At(x0, y0 + 1) * (1 - tx) * ty;
        var h11 = At(x0 + 1, y0 + 1) * tx * ty;
        return h00 + h10 + h01 + h11;
    }
}

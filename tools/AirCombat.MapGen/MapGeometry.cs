using AirCombat.Core.Geo;

namespace AirCombat.MapGen;

/// <summary>
/// The geographic box the generator samples: a square map of <see cref="SizeMeters"/> side
/// anchored at a WGS84 origin (its south-west corner), divided into a
/// <see cref="Cells"/>×<see cref="Cells"/> elevation grid. Cell centers use the same
/// equirectangular math as <see cref="GeoTransform.ToGeo"/>, so the sampled grid lines up
/// exactly with the sim's local frame (origin = the map's local (0,0) corner).
/// </summary>
/// <param name="OriginLat">Origin latitude (degrees) of the map's south-west corner.</param>
/// <param name="OriginLon">Origin longitude (degrees) of the map's south-west corner.</param>
/// <param name="OriginAlt">Origin altitude (meters) of the map's local Z=0 plane.</param>
/// <param name="SizeMeters">Map size (meters, square).</param>
/// <param name="Cells">Grid resolution (cells per side).</param>
public sealed record MapGeometry(double OriginLat, double OriginLon, double OriginAlt, double SizeMeters, int Cells)
{
    /// <summary>Cell size (meters per side).</summary>
    public double CellSize => SizeMeters / Cells;

    /// <summary>
    /// The WGS84 (lat, lon) of grid cell (row, col) center. Row 0 = south, col 0 = west,
    /// matching the sim's <c>[y][x]</c> heightmap convention (row 0 = south) and its local
    /// (0,0) = south-west corner. The math mirrors <see cref="GeoTransform.ToGeo"/> applied
    /// to the cell-center local position, so a sampled grid is geographically exact.
    /// </summary>
    public (double Lat, double Lon) CellCenter(int row, int col)
    {
        var x = (col + 0.5) * CellSize;   // meters east of the origin
        var y = (row + 0.5) * CellSize;   // meters north of the origin
        var dLat = y / GeoTransform.EarthRadius * 180.0 / Math.PI;
        var dLon = x / (GeoTransform.EarthRadius * Math.Cos(OriginLat * Math.PI / 180.0)) * 180.0 / Math.PI;
        return (OriginLat + dLat, OriginLon + dLon);
    }

    /// <summary>All cell centers in row-major order (row 0 = south first), for batched sampling.</summary>
    public (double Lat, double Lon)[] AllCellCenters()
    {
        var pts = new (double Lat, double Lon)[Cells * Cells];
        for (var r = 0; r < Cells; r++)
            for (var c = 0; c < Cells; c++)
                pts[r * Cells + c] = CellCenter(r, c);
        return pts;
    }
}

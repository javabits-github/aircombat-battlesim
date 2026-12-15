using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The bilinear terrain sampler (W4 - lifted from the web viewer into the shared library):
/// cell-center exactness, bilinear interpolation, edge clamping. The lifted tests are the web
/// viewer's originals (the lift is a move, the contract is unchanged); the extra shapes pin the
/// edge cases the 3D view's mesh builder can hand it (flat, single-cell, non-square).
/// </summary>
public class TerrainSamplerTests
{
    private static readonly double[][] Slope =
    [
        [0.0, 100.0],
        [100.0, 200.0],
    ];

    [Fact]
    public void ReadsCellCentersExact()
    {
        var s = new TerrainSampler(Slope, 40_000, 40_000);

        // A cell's center (x = W*(c+0.5)/N) reads its own value exactly.
        Assert.Equal(0.0, s.HeightAt(10_000, 10_000), 6);   // cell (0, 0)
        Assert.Equal(200.0, s.HeightAt(30_000, 30_000), 6); // cell (1, 1)
    }

    [Fact]
    public void InterpolatesBilinearly()
    {
        var s = new TerrainSampler(Slope, 40_000, 40_000);

        // The map center is the average of the four cells.
        Assert.Equal(100.0, s.HeightAt(20_000, 20_000), 6);
    }

    [Fact]
    public void ClampsOutsideTheGrid()
    {
        var s = new TerrainSampler(Slope, 40_000, 40_000);

        // Beyond the map edges it holds the nearest edge cell's value.
        Assert.Equal(0.0, s.HeightAt(0, 0), 6);
        Assert.Equal(200.0, s.HeightAt(40_000, 40_000), 6);
    }

    [Fact]
    public void FlatGridReadsConstant()
    {
        var flat = new double[8][];
        for (var r = 0; r < 8; r++)
        {
            flat[r] = new double[8]; // all zero - the sea
        }

        var s = new TerrainSampler(flat, 400_000, 400_000);

        Assert.Equal(0.0, s.HeightAt(0, 0), 9);
        Assert.Equal(0.0, s.HeightAt(200_000, 399_999), 9);
        Assert.Equal(0.0, s.HeightAt(400_000, 400_000), 9);
    }

    [Fact]
    public void SingleCellGridReadsItsValueEverywhere()
    {
        var s = new TerrainSampler([new double[] { 1500.0 }], 10_000, 10_000);

        Assert.Equal(1500.0, s.HeightAt(0, 0), 9);
        Assert.Equal(1500.0, s.HeightAt(5_000, 5_000), 9);
        Assert.Equal(1500.0, s.HeightAt(10_000, 10_000), 9);
    }

    [Fact]
    public void CellSpacingScalesByTheMapExtents()
    {
        // A 2x2 grid on a 40 km x 20 km map: the x cells are 20 km wide, the y cells 10 km.
        // (The sampler assumes a square grid - rows == columns, the web viewer's original
        // contract, HeightmapTerrain's too - but the two axes scale independently by extent.)
        var s = new TerrainSampler([new[] { 0.0, 100.0 }, new[] { 100.0, 200.0 }], 40_000, 20_000);

        // Cell centers: x = W*(c+0.5)/2 -> 10 km / 30 km; y = D*(r+0.5)/2 -> 5 km / 15 km.
        Assert.Equal(0.0, s.HeightAt(10_000, 5_000), 6);   // the (0,0) cell's center
        Assert.Equal(100.0, s.HeightAt(30_000, 5_000), 6); // the (1,0) cell's center
        Assert.Equal(100.0, s.HeightAt(10_000, 15_000), 6); // the (0,1) cell's center

        // The map center is the average of the four cells.
        Assert.Equal(100.0, s.HeightAt(20_000, 10_000), 6);
    }

    [Fact]
    public void RejectsAnEmptyGrid()
    {
        Assert.Throws<ArgumentException>(() => new TerrainSampler([], 40_000, 40_000));
        Assert.Throws<ArgumentNullException>(() => new TerrainSampler(null!, 40_000, 40_000));
    }
}

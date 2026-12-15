using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The elevation color ramp (W4 - lifted from the web viewer's <c>TerrainSurface</c>): the
/// stop colors are exact, the interpolation truncates toward zero exactly as the web viewer's
/// original arithmetic did (the lift keeps the rendering byte-identical - the web tests pin the
/// SVG strings, these pin the bytes underneath), and the sea/land step keeps the coastline sharp.
/// </summary>
public class TerrainPaletteTests
{
    [Theory]
    [InlineData(-5_000)]  // deep sea
    [InlineData(-0.001)]  // just under the step
    [InlineData(0.0)]     // the sea/land step itself
    public void AtOrBelowSeaLevel_IsTheSeaColor(double h)
    {
        Assert.Equal(TerrainPalette.Sea, TerrainPalette.ColorAt(h));
        Assert.Equal(((byte)14, (byte)24, (byte)48), TerrainPalette.ColorAt(h));
    }

    [Theory]
    [InlineData(1.0, (byte)45, (byte)74, (byte)53)]   // the lowland stop, exact
    [InlineData(300.0, (byte)90, (byte)82, (byte)56)] // the mid stop, exact
    [InlineData(800.0, (byte)122, (byte)114, (byte)104)] // the high stop, exact
    [InlineData(1500.0, (byte)201, (byte)201, (byte)194)] // the peak stop, exact
    public void AtTheStops_IsTheStopColorExact(double h, byte r, byte g, byte b)
    {
        Assert.Equal(((byte)r, (byte)g, (byte)b), TerrainPalette.ColorAt(h));
    }

    [Theory]
    [InlineData(5_000)]
    [InlineData(8_848)] // Everest, for the record
    public void AtOrAboveThePeak_IsThePeakColor(double h)
    {
        Assert.Equal(TerrainPalette.Peak, TerrainPalette.ColorAt(h));
    }

    [Fact]
    public void BetweenTheStops_InterpolatesWithTruncation()
    {
        // The sea->lowland segment's midpoint (t = 0.5): 14+31*0.5 = 29.5 truncates to 29,
        // 24+50*0.5 = 49 exactly, 48+5*0.5 = 50.5 truncates to 50 - the web viewer's
        // (int) arithmetic, kept byte-identical.
        Assert.Equal(((byte)29, (byte)49, (byte)50), TerrainPalette.ColorAt(0.5));

        // The lowland->mid segment's midpoint (150.5 m, t = 0.5): 67.5 -> 67, 78, 54.5 -> 54.
        Assert.Equal(((byte)67, (byte)78, (byte)54), TerrainPalette.ColorAt(150.5));

        // The high->peak segment's midpoint (1150 m, t = 0.5): 161.5 -> 161, 157.5 -> 157, 149.
        Assert.Equal(((byte)161, (byte)157, (byte)149), TerrainPalette.ColorAt(1150.0));
    }

    [Fact]
    public void NaN_FallsThroughToThePeakColor()
    {
        // The web viewer's original behavior (a NaN height never matches a stop comparison and
        // falls out of the ramp) - kept, not tightened, so the lift stays a move.
        Assert.Equal(TerrainPalette.Peak, TerrainPalette.ColorAt(double.NaN));
    }

    [Fact]
    public void TheRampNeverLeavesTheByteRange()
    {
        // Every height maps to a valid color (the mesh builder feeds these straight to vertex
        // colors - an out-of-range byte would wrap).
        for (var h = -1000.0; h <= 3000.0; h += 7.3)
        {
            var (r, g, b) = TerrainPalette.ColorAt(h);
            Assert.InRange(r, (byte)0, (byte)255);
            Assert.InRange(g, (byte)0, (byte)255);
            Assert.InRange(b, (byte)0, (byte)255);
        }
    }
}

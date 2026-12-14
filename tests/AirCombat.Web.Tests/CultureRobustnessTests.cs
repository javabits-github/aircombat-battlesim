using System.Globalization;
using AirCombat.Core.Entities;
using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// T3.4(f): the web viewer renders in the user's browser, whose culture may be
/// comma-decimal - where "123,4" inside an SVG coordinate parses as two numbers and
/// silently breaks the geometry (and where the existing tests' invariant-culture
/// round-trips would fail). These tests pin that every SVG/tooltip/event string the
/// viewer emits is byte-identical under a comma-decimal culture (de-DE) and the
/// invariant culture, so the CI run no longer needs the
/// <c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT</c> mask.
/// </summary>
public class CultureRobustnessTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>A comma-decimal culture, or null when the runtime is in invariant mode.</summary>
    private static CultureInfo? TryCommaDecimal()
    {
        try { return new CultureInfo("de-DE"); }
        catch (CultureNotFoundException) { return null; }
    }

    /// <summary>Run <paramref name="produce"/> under both cultures and assert identical output.</summary>
    private static void AssertCultureIndependent(Func<string> produce, string what)
    {
        var de = TryCommaDecimal();
        if (de is null) return; // invariant mode: nothing to verify
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Invariant;
            var invariantOutput = produce();
            CultureInfo.CurrentCulture = de;
            var deOutput = produce();
            Assert.True(deOutput == invariantOutput,
                $"{what} must be identical in the invariant and de-DE cultures (invariant: '{invariantOutput}', de-DE: '{deOutput}').");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Svg_Shapes_Are_Culture_Independent()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        AssertCultureIndependent(() => MapSvg.AircraftPoints(10) + " " + MapSvg.WreckPath(5), "MapSvg shapes");
        AssertCultureIndependent(() => MapSvg.MapDiamondPoints(proj, 40_000, 40_000), "MapSvg.MapDiamondPoints");
        AssertCultureIndependent(() => MapSvg.BaseTransform(proj, null, 12_345, 6_789), "MapSvg.BaseTransform");
        AssertCultureIndependent(
            () => MapSvg.LabelFor(new Drawable { Px = 100.5, Py = 200.25, Size = 10, Fill = "#3b82f6", Label = "Viper 1" }, true) ?? "",
            "MapSvg.LabelFor");
        // A 1000-minute battle: the minutes field crosses the digit-grouping threshold.
        AssertCultureIndependent(() => MapSvg.FormatTime(60_061), "MapSvg.FormatTime");
    }

    [Fact]
    public void ScaleBar_Label_Is_Culture_Independent() =>
        AssertCultureIndependent(() => ScaleBar.FormatDistance(5_000) + " | " + ScaleBar.FormatDistance(2_500) + " | " + ScaleBar.FormatDistance(500),
            "ScaleBar.FormatDistance");

    [Fact]
    public void ViewTransform_Is_Culture_Independent()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        proj.SetView(2.5, 123.45, -67.8);
        AssertCultureIndependent(() => proj.ViewTransform, "MapProjection.ViewTransform");
    }

    [Fact]
    public void TerrainSurface_Is_Culture_Independent()
    {
        var proj = new MapProjection(40_000, 40_000, view: 1000);
        // Fractional heights so the projected coordinates carry decimals.
        var grid = new double[][]
        {
            new[] { 0.0, 12.5, 34.25, 8.75 },
            new[] { 12.5, 98.5, 123.75, 45.25 },
            new[] { 34.25, 123.75, 456.5, 78.25 },
            new[] { 8.75, 45.25, 78.25, 1.5 },
        };
        AssertCultureIndependent(() => TerrainSurface.Build(proj, grid, 40_000, 40_000) ?? "", "TerrainSurface.Build");
    }

    [Fact]
    public void Renderer_Transforms_And_Tooltips_Are_Culture_Independent()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                // A high jet (altitude >= 1000 m forces digit grouping in de-DE) at a
                // fractional heading, plus a ground station and a ship.
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, Name = "Viper 1", Faction = 0,
                    X = 12_345.6, Y = 20_000, Z = 12_345, Alive = true, Heading = 1.234, Airspeed = 612.5 },
                new EntityData { Id = 2, Kind = (int)EntityKind.GroundStation, Name = "Radar", Faction = 1,
                    X = 5_000.5, Y = 6_000.25, Alive = true },
                new EntityData { Id = 3, Kind = (int)EntityKind.Ship, Name = "Carrier", Faction = 0,
                    X = 30_000, Y = 30_000, Alive = true },
            },
        };
        AssertCultureIndependent(
            () => string.Join(" | ", MapRenderer.Render(frame).Select(d => d.Transform + " <" + d.Tooltip + ">")),
            "MapRenderer transforms/tooltips");
    }
}

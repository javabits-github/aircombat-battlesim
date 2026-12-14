using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AirCombat.Core;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;
using AirCombat.MapGen;

namespace AirCombat.MapGen.Tests;

/// <summary>Tests for the map generator's pure logic (no network, no I/O beyond temp files).</summary>
public class MapGenTests
{
    // --- MapGenCli.Parse ---------------------------------------------------------------

    [Fact]
    public void Parse_Reads_All_Options()
    {
        var (opts, error) = MapGenCli.Parse(new[]
        {
            "--name", "My Coast", "--lat", "37.5", "--lon", "26.7",
            "--alt", "5", "--size", "20000", "--cells", "10",
            "--era", "ColdWar", "--source", "file", "--grid-file", "g.csv",
            "--out", "o.json", "--preview", "p.svg",
        });
        Assert.Null(error);
        Assert.NotNull(opts);
        Assert.Equal("My Coast", opts!.Name);
        Assert.Equal(37.5, opts.Lat, 6);
        Assert.Equal(26.7, opts.Lon, 6);
        Assert.Equal(5, opts.Alt, 6);
        Assert.Equal(20_000, opts.Size, 3);
        Assert.Equal(10, opts.Cells);
        Assert.Equal(Era.ColdWar, opts.Era);
        Assert.Equal("file", opts.Source);
        Assert.Equal("g.csv", opts.GridFile);
        Assert.Equal("o.json", opts.Out);
        Assert.Equal("p.svg", opts.Preview);
    }

    [Fact]
    public void Parse_Applies_Defaults()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--name", "N", "--lat", "1", "--lon", "2" });
        Assert.Null(error);
        Assert.Equal(400_000, opts!.Size, 3);
        Assert.Equal(80, opts.Cells);
        Assert.Equal("api", opts.Source);
        Assert.Equal(Era.Modern, opts.Era);
        Assert.Equal(0, opts.Alt, 6);
        Assert.Null(opts.Out);
        Assert.Null(opts.Preview);
    }

    [Fact]
    public void Parse_Missing_Name_Is_An_Error()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--lat", "1", "--lon", "2" });
        Assert.Null(opts);
        Assert.Contains("--name", error);
    }

    [Fact]
    public void Parse_Missing_LatLon_Is_An_Error()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--name", "N" });
        Assert.Null(opts);
        Assert.Contains("--lat", error);
    }

    [Fact]
    public void Parse_Out_Of_Range_Lat_Is_An_Error()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--name", "N", "--lat", "91", "--lon", "2" });
        Assert.Null(opts);
        Assert.NotNull(error);
    }

    [Fact]
    public void Parse_File_Source_Without_GridFile_Is_An_Error()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--name", "N", "--lat", "1", "--lon", "2", "--source", "file" });
        Assert.Null(opts);
        Assert.Contains("--grid-file", error);
    }

    [Fact]
    public void Parse_Unknown_Arg_Is_An_Error()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--bogus", "x" });
        Assert.Null(opts);
        Assert.Contains("--bogus", error);
    }

    [Fact]
    public void Parse_Help_Returns_The_UseText()
    {
        var (opts, error) = MapGenCli.Parse(new[] { "--help" });
        Assert.Null(opts);
        Assert.Equal(MapGenCli.Help, error);
    }

    // --- MapGeometry -------------------------------------------------------------------

    [Fact]
    public void CellCenter_Matches_GeoTransform()
    {
        // The generator's cell-center math must agree with the sim's GeoTransform, so a
        // sampled grid is geographically exact.
        var geo = new MapGeometry(37.46982, 26.67243, 0, 40_000, 40);
        var transform = new GeoTransform(37.46982, 26.67243, 0);
        var cell = geo.CellSize;

        for (var r = 0; r < 40; r += 13)
        {
            for (var c = 0; c < 40; c += 11)
            {
                var (lat, lon) = geo.CellCenter(r, c);
                var (tLat, tLon, _) = transform.ToGeo(new Vec3((c + 0.5) * cell, (r + 0.5) * cell, 0));
                Assert.Equal(tLat, lat, 9);
                Assert.Equal(tLon, lon, 9);
            }
        }
    }

    [Fact]
    public void CellSize_Is_Size_Divided_By_Cells()
    {
        Assert.Equal(1_000, new MapGeometry(0, 0, 0, 40_000, 40).CellSize, 6);
        Assert.Equal(2_000, new MapGeometry(0, 0, 0, 20_000, 10).CellSize, 6);
    }

    [Fact]
    public void AllCellCenters_Are_Row_Major()
    {
        var geo = new MapGeometry(10, 20, 0, 10_000, 2);
        var pts = geo.AllCellCenters();
        Assert.Equal(4, pts.Length);
        // Row 0 (south) first: the first two points are the south row (lower lat).
        Assert.True(pts[0].Lat < pts[2].Lat);
        // Within a row, west (lower lon) first.
        Assert.True(pts[0].Lon < pts[1].Lon);
    }

    // --- MapGenerator ------------------------------------------------------------------

    [Fact]
    public void Build_Produces_A_Valid_MapFile()
    {
        var opts = new MapGenOptions { Name = "Test Map", Lat = 37.5, Lon = 26.7, Alt = 5, Size = 20_000, Cells = 10, Era = Era.ColdWar };
        var grid = new double[10][];
        for (var i = 0; i < 10; i++) grid[i] = new double[10];
        var map = MapGenerator.Build(opts, grid);

        Assert.Equal("Test Map", map.Name);
        Assert.Equal(Era.ColdWar, map.Era);
        Assert.Equal(20_000, map.Width, 3);
        Assert.Equal(20_000, map.Depth, 3);
        Assert.Equal(37.5, map.OriginLat, 6);
        Assert.Equal(26.7, map.OriginLon, 6);
        Assert.Equal(5, map.OriginAlt, 6);
        // Bases at the 10% / 90% corners (the BattleArea.ForEra convention).
        Assert.Equal(2_000, map.BlueBase[0], 3);
        Assert.Equal(2_000, map.BlueBase[1], 3);
        Assert.Equal(18_000, map.RedBase[0], 3);
        Assert.Equal(18_000, map.RedBase[1], 3);
        // Terrain.
        Assert.NotNull(map.Terrain);
        Assert.Equal("heightmap", map.Terrain!.Type);
        Assert.Equal(10, map.Terrain.Grid!.Length);
        Assert.Equal(10, map.Terrain.Grid[0].Length);
        Assert.Equal(2_000, map.Terrain.CellSize, 3); // 20000 / 10
    }

    [Fact]
    public void Build_Rounds_Elevations_To_0p1m()
    {
        var opts = new MapGenOptions { Name = "T", Lat = 0, Lon = 0, Size = 10_000, Cells = 2 };
        var map = MapGenerator.Build(opts, new double[][] { new[] { 57.123456, 0.04 }, new[] { 100.96, 1500.0 } });
        Assert.Equal(57.1, map.Terrain!.Grid![0][0], 6);
        Assert.Equal(0.0, map.Terrain.Grid[0][1], 6);
        Assert.Equal(101.0, map.Terrain.Grid[1][0], 6);
        Assert.Equal(1500.0, map.Terrain.Grid[1][1], 6);
    }

    [Fact]
    public void ToJson_Uses_CamelCase_And_StringEra()
    {
        var opts = new MapGenOptions { Name = "T", Lat = 1, Lon = 2, Size = 10_000, Cells = 2, Era = Era.Modern };
        var json = MapGenerator.ToJson(MapGenerator.Build(opts, new double[][] { new double[] { 0, 1 }, new double[] { 2, 3 } }));
        Assert.Contains("\"name\"", json);
        Assert.Contains("\"era\": \"Modern\"", json);
        Assert.Contains("\"originLat\"", json);
        Assert.Contains("\"blueBase\"", json);
        Assert.Contains("\"cellSize\"", json);
        Assert.Contains("\n  ", json); // indented
    }

    [Fact]
    public void ToJson_RoundTrips_Through_MapLoader()
    {
        var opts = new MapGenOptions { Name = "RT", Lat = 37.0, Lon = 26.0, Size = 40_000, Cells = 4 };
        var grid = new double[][]
        {
            new double[] { 0, 10, 20, 30 },
            new double[] { 40, 50, 60, 70 },
            new double[] { 80, 90, 100, 110 },
            new double[] { 120, 130, 140, 150 },
        };
        var json = MapGenerator.ToJson(MapGenerator.Build(opts, grid));
        var area = MapLoader.LoadJson(json);

        Assert.Equal("RT", area.Name);
        Assert.Equal(Era.Modern, area.Era);
        Assert.Equal(40_000, area.Width, 3);
        Assert.Equal(40_000, area.Depth, 3);
        Assert.IsType<HeightmapTerrain>(area.Terrain);
        // Sampling at a cell center returns that cell's value exactly (cell = 10000 m).
        Assert.Equal(0, area.Terrain.HeightAt(5_000, 5_000), 3);   // cell (0,0) center
        Assert.Equal(50, area.Terrain.HeightAt(15_000, 15_000), 3); // cell (1,1) center
        Assert.Equal(150, area.Terrain.HeightAt(35_000, 35_000), 3); // cell (3,3) center
    }

    [Fact]
    public void FromJson_RoundTrips()
    {
        var opts = new MapGenOptions { Name = "RT", Lat = 10.5, Lon = -20.25, Alt = 3, Size = 30_000, Cells = 3, Era = Era.WorldWarTwo };
        var grid = new double[][] { new double[] { 1, 2, 3 }, new double[] { 4, 5, 6 }, new double[] { 7, 8, 9 } };
        var back = MapGenerator.FromJson(MapGenerator.ToJson(MapGenerator.Build(opts, grid)));

        Assert.Equal("RT", back.Name);
        Assert.Equal(Era.WorldWarTwo, back.Era);
        Assert.Equal(10.5, back.OriginLat, 6);
        Assert.Equal(-20.25, back.OriginLon, 6);
        Assert.Equal(3, back.OriginAlt, 6);
        Assert.Equal(30_000, back.Width, 3);
        Assert.Equal(10_000, back.Terrain!.CellSize, 3); // 30000 / 3
        Assert.Equal(9, back.Terrain.Grid![2][2], 6);
    }

    // --- FileElevationSource -----------------------------------------------------------

    [Fact]
    public void ParseGrid_Reads_Csv()
    {
        var grid = FileElevationSource.ParseGrid("1,2,3\n4 5 6\n7,8,9\n");
        Assert.Equal(3, grid.Length);
        Assert.Equal(3, grid[0].Length);
        Assert.Equal(1, grid[0][0], 6);
        Assert.Equal(5, grid[1][1], 6);
        Assert.Equal(9, grid[2][2], 6);
    }

    [Fact]
    public void ParseGrid_Reads_Json()
    {
        var grid = FileElevationSource.ParseGrid("[[1,2],[3,4]]");
        Assert.Equal(2, grid.Length);
        Assert.Equal(2, grid[0].Length);
        Assert.Equal(4, grid[1][1], 6);
    }

    [Fact]
    public void ParseGrid_Detects_Format_By_First_Char()
    {
        Assert.Equal(2, FileElevationSource.ParseGrid("  [[1,2],[3,4]]").Length); // leading ws then '[' -> JSON
        Assert.Equal(2, FileElevationSource.ParseGrid("  1,2\n3,4").Length);       // no '[' -> CSV
    }

    [Fact]
    public void ParseGrid_Rejects_Ragged_Grid()
    {
        Assert.Throws<InvalidDataException>(() => FileElevationSource.ParseGrid("1,2,3\n4,5\n"));
    }

    [Fact]
    public async Task SampleAsync_Reads_A_File()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllTextAsync(path, "1,2\n3,4\n");
        try
        {
            var grid = await new FileElevationSource(path).SampleAsync(new MapGeometry(0, 0, 0, 10_000, 2));
            Assert.Equal(2, grid.Length);
            Assert.Equal(4, grid[1][1], 6);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task SampleAsync_Rejects_A_Grid_That_Does_Not_Match_Cells()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllTextAsync(path, "1,2,3\n4,5,6\n7,8,9\n"); // 3x3
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(
                () => new FileElevationSource(path).SampleAsync(new MapGeometry(0, 0, 0, 10_000, 4)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task SampleAsync_Missing_File_Throws()
    {
        var source = new FileElevationSource(Path.Combine(Path.GetTempPath(), "aircombat-mapgen-no-such-file.csv"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => source.SampleAsync(new MapGeometry(0, 0, 0, 10_000, 2)));
    }

    // --- OpenTopoDataSource (request building + response parsing; no live fetch) -------

    [Fact]
    public void BuildUrl_Formats_Locations()
    {
        var centers = new (double, double)[] { (1.0, 2.0), (3.5, -4.25) };
        var url = OpenTopoDataSource.BuildUrl(centers, 0, 2);
        Assert.StartsWith(OpenTopoDataSource.Endpoint + "?locations=", url);
        Assert.Contains("1,2|3.5,-4.25", url); // pipe separates locations
    }

    [Fact]
    public void BuildUrl_Uses_A_Decimal_Point_Not_A_Comma()
    {
        // The comma separates latitude from longitude, so the decimal separator must be '.'.
        var url = OpenTopoDataSource.BuildUrl(new (double, double)[] { (1.5, 2.5) }, 0, 1);
        Assert.Contains("1.5,2.5", url);
        Assert.DoesNotContain("1,5", url);
    }

    [Fact]
    public void ParseResponse_Reads_Elevations_And_Treats_Null_As_Sea()
    {
        var json = """{"results":[{"elevation":123.4,"name":"SRTM 90m"},{"elevation":null,"name":"SRTM 90m"},{"elevation":57,"name":"SRTM 90m"}]}""";
        var elev = OpenTopoDataSource.ParseResponse(json, 3);
        Assert.Equal(123.4, elev[0], 6);
        Assert.Equal(0.0, elev[1], 6); // null -> sea level
        Assert.Equal(57.0, elev[2], 6);
    }

    [Fact]
    public void ParseResponse_Rejects_A_Wrong_Result_Count()
    {
        Assert.Throws<InvalidDataException>(() => OpenTopoDataSource.ParseResponse("""{"results":[{"elevation":1}]}""", 2));
    }

    [Fact]
    public void ParseResponse_Rejects_A_Missing_Results_Array()
    {
        Assert.Throws<InvalidDataException>(() => OpenTopoDataSource.ParseResponse("""{"foo":1}""", 1));
    }

    // --- OpenTopoDataSource (retry logic, offline via a fake HTTP handler) -------------

    /// <summary>
    /// A fake HTTP handler that returns a scripted sequence of responses (repeating the last
    /// one once the queue is exhausted) and counts every request, so the retry logic can be
    /// exercised offline.
    /// </summary>
    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        private readonly List<(HttpStatusCode Status, string Body)> _responses;
        private int _index;

        public int RequestCount { get; private set; }

        public FakeHttpHandler(params (HttpStatusCode, string)[] responses)
            => _responses = responses.ToList();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            var (status, body) = _responses[Math.Min(_index, _responses.Count - 1)];
            _index++;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body),
            });
        }
    }

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);
    private static (HttpStatusCode, string) Status(HttpStatusCode status) => (status, "");

    /// <summary>Build a source whose HTTP client is backed by the given fake handler (zero backoff so retries are instant).</summary>
    private static (OpenTopoDataSource Source, FakeHttpHandler Handler) MakeSource(params (HttpStatusCode, string)[] responses)
    {
        var handler = new FakeHttpHandler(responses);
        var source = new OpenTopoDataSource(new HttpClient(handler), TimeSpan.Zero);
        return (source, handler);
    }

    // A 1-cell grid makes exactly one request in SampleAsync (no inter-batch delay).
    private static MapGeometry OneCell => new(0, 0, 0, 10_000, 1);

    [Fact]
    public async Task Retry_On_429_Then_Success()
    {
        var (source, handler) = MakeSource(
            Status(HttpStatusCode.TooManyRequests),
            Status(HttpStatusCode.TooManyRequests),
            Ok("""{"results":[{"elevation":123.4}]}"""));
        var grid = await source.SampleAsync(OneCell);
        Assert.Equal(3, handler.RequestCount); // 429, 429 -> retry -> 200
        Assert.Equal(123.4, grid[0][0], 6);
    }

    [Fact]
    public async Task Retry_On_5xx_Then_Success()
    {
        var (source, handler) = MakeSource(
            Status(HttpStatusCode.InternalServerError),
            Ok("""{"results":[{"elevation":123.4}]}"""));
        var grid = await source.SampleAsync(OneCell);
        Assert.Equal(2, handler.RequestCount); // 500 -> retry -> 200
        Assert.Equal(123.4, grid[0][0], 6);
    }

    [Fact]
    public async Task Gives_Up_After_MaxRetries()
    {
        var (source, handler) = MakeSource(Status(HttpStatusCode.TooManyRequests)); // repeats forever
        await Assert.ThrowsAsync<InvalidDataException>(() => source.SampleAsync(OneCell));
        Assert.Equal(9, handler.RequestCount); // attempts 0..8 (maxRetries = 8)
    }

    [Fact]
    public async Task Other_4xx_Fails_Immediately_Without_Retry()
    {
        var (source, handler) = MakeSource(Status(HttpStatusCode.NotFound));
        await Assert.ThrowsAsync<HttpRequestException>(() => source.SampleAsync(OneCell));
        Assert.Equal(1, handler.RequestCount); // a real error is not retried
    }

    // --- PreviewRenderer ---------------------------------------------------------------

    [Fact]
    public void TerrainColor_Sea_Is_Dark_Blue()
    {
        Assert.Equal("rgb(14,24,48)", PreviewRenderer.TerrainColor(0));
        Assert.Equal("rgb(14,24,48)", PreviewRenderer.TerrainColor(-5));
    }

    [Fact]
    public void TerrainColor_Matches_The_Web_Ramp_Stops()
    {
        Assert.Equal("rgb(45,74,53)", PreviewRenderer.TerrainColor(1));     // lowland
        Assert.Equal("rgb(122,114,104)", PreviewRenderer.TerrainColor(800)); // high
        Assert.Equal("rgb(201,201,194)", PreviewRenderer.TerrainColor(1500)); // peak
        Assert.Equal("rgb(201,201,194)", PreviewRenderer.TerrainColor(3000)); // above peak -> peak
    }

    [Fact]
    public void TerrainColor_Interpolates_Between_Stops()
    {
        // Midpoint between lowland (1 m) and mid (300 m): t = 0.5.
        Assert.Equal("rgb(67,78,54)", PreviewRenderer.TerrainColor(150.5));
    }

    [Fact]
    public void RenderSvg_Produces_One_Rect_Per_Cell_Plus_Background()
    {
        var grid = new double[][]
        {
            new double[] { 0, 0, 0, 0 },
            new double[] { 0, 100, 100, 0 },
            new double[] { 0, 100, 100, 0 },
            new double[] { 0, 0, 0, 0 },
        };
        var svg = PreviewRenderer.RenderSvg(grid, "Test Map", 40_000, 37.5, 26.7);
        Assert.StartsWith("<svg", svg);
        Assert.Contains("</svg>", svg);
        Assert.Equal(16, CountOccurrences(svg, "fill=\"rgb(")); // exactly the 16 cells
        Assert.Contains("Test Map", svg);
        Assert.Contains("37.5", svg);
        Assert.Contains("rgb(14,24,48)", svg); // sea
    }

    [Fact]
    public void RenderSvg_Places_Row0_At_The_Bottom()
    {
        // Row 0 = south must be drawn lowest on the page (largest y).
        var grid = new double[][]
        {
            new double[] { 100, 0 }, // row 0 (south)
            new double[] { 0, 0 },   // row 1 (north)
        };
        var ys = ExtractCellYs(PreviewRenderer.RenderSvg(grid, "T", 10_000, 0, 0));
        Assert.Equal(4, ys.Count);
        Assert.True(ys[0] > ys[2]);        // row 0 is below row 1
        Assert.Equal(ys[0], ys[1], 3);     // same row -> same y
        Assert.Equal(ys[2], ys[3], 3);
    }

    // --- Helpers -----------------------------------------------------------------------

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var idx = 0;
        while ((idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) != -1)
        {
            count++;
            idx += needle.Length;
        }
        return count;
    }

    private static List<double> ExtractCellYs(string svg)
    {
        var ys = new List<double>();
        foreach (Match m in Regex.Matches(svg, @"<rect x=""[\d.]+"" y=""([\d.]+)""[^>]*fill=""rgb\("))
            ys.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return ys;
    }
}

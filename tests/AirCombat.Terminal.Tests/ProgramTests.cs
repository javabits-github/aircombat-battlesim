using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Terminal;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for the terminal <see cref="Program"/> helpers that were previously untested:
/// scenario construction, weather/map/data-dir resolution, the two CSV writers, the summary
/// printer, the interactive game loop, and the small console/diagnostics helpers. The
/// console-writing tests (summary, fail, interactive) redirect the global
/// <c>Console.Out</c>/<c>Console.Error</c>; parallelization is disabled for this project
/// (see <c>AssemblyInfo.cs</c>) so they can't race.
/// </summary>
public class ProgramTests
{
    // --- CreateSim ---------------------------------------------------------------------

    [Theory]
    [InlineData("skirmish")]
    [InlineData("modern")]
    [InlineData("wwii")]
    [InlineData("coldwar")]
    public void CreateSim_Builds_Each_Scenario(string scenario)
    {
        var sim = Program.CreateSim(scenario, 1234, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(error);
        Assert.NotNull(sim);
        Assert.False(sim!.BattleOver); // a fresh battle is in progress
        Assert.True(sim.Aircraft.Count > 0);
    }

    [Fact]
    public void CreateSim_Unknown_Scenario_Is_An_Error()
    {
        var sim = Program.CreateSim("bogus", 1234, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(sim);
        Assert.NotNull(error);
        Assert.Contains("bogus", error);
    }

    [Fact]
    public void CreateSim_Unknown_Weather_Is_An_Error()
    {
        var sim = Program.CreateSim("skirmish", 1234, null, 1.0, 1.0, null, "bogus", out var error);
        Assert.Null(sim);
        Assert.NotNull(error);
        Assert.Contains("bogus", error);
    }

    [Fact]
    public void CreateSim_A_Missing_Map_Is_An_Error()
    {
        var sim = Program.CreateSim("skirmish", 1234, "no-such-map.json", 1.0, 1.0, null, null, out var error);
        Assert.Null(sim);
        Assert.NotNull(error);
        Assert.Contains("no-such-map.json", error);
    }

    // --- ResolveWeather ----------------------------------------------------------------

    [Theory]
    [InlineData("clear")]
    [InlineData("overcast")]
    [InlineData("storm")]
    [InlineData("clear-varying")]
    [InlineData("overcast-varying")]
    [InlineData("storm-varying")]
    public void ResolveWeather_Known_Presets_Return_A_Weather(string name)
    {
        var weather = Program.ResolveWeather(name, out var error);
        Assert.Null(error);
        Assert.NotNull(weather);
    }

    [Fact]
    public void ResolveWeather_Storm_Is_Wetter_Than_Clear()
    {
        var storm = Program.ResolveWeather("storm", out _)!;
        var clear = Program.ResolveWeather("clear", out _)!;
        Assert.True(storm.Precipitation > clear.Precipitation);
    }

    [Fact]
    public void ResolveWeather_Unknown_Name_Is_An_Error()
    {
        var weather = Program.ResolveWeather("bogus", out var error);
        Assert.Null(weather);
        Assert.NotNull(error);
        Assert.Contains("bogus", error);
    }

    // --- ResolveMapPath ----------------------------------------------------------------

    [Fact]
    public void ResolveMapPath_A_Bare_Name_Resolves_To_The_Data_Dir()
    {
        // A bare name (no separator, no .json) is resolved to data/maps/<name>.json by
        // walking up from the app base / working directory. The repo ships data/maps/ridge.json.
        var path = Program.ResolveMapPath("ridge");
        Assert.EndsWith("ridge.json", path);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void ResolveMapPath_A_Path_Is_Used_As_Is()
    {
        Assert.Equal("some/dir/map.json", Program.ResolveMapPath("some/dir/map.json"));
    }

    // --- LocateDataSubDir --------------------------------------------------------------

    [Theory]
    [InlineData("aircraft")]
    [InlineData("missiles")]
    public void LocateDataSubDir_Finds_The_Repo_Data_Directory(string subDir)
    {
        var path = Program.LocateDataSubDir(subDir);
        Assert.EndsWith(subDir, path);
        Assert.True(Directory.Exists(path));
    }

    // --- WriteLockLosses ---------------------------------------------------------------

    [Fact]
    public void WriteLockLosses_Writes_The_Header_And_A_Row()
    {
        var sim = NewSim();
        sim.LockLosses.Add(new LockLoss(
            Time: 12.3, MissileId: 7, MissileName: "PL-15-0090",
            LauncherId: 2, LauncherName: "Blue 1", TargetId: 5, TargetName: "Red 3",
            DistToLauncher: 12000, LauncherRadarRange: 100000, TargetRcs: 1.5,
            EffectiveRadarRange: 80000, Jammed: true, LauncherAlive: true,
            HasDataLink: true, AlliedHolding: 2, NearestAllyDist: 3000,
            EstimateAge: 0.1, EstimateError: 150, MissileDistToTarget: 5000,
            MissileAge: 10.5, MissileState: "Coast"));

        var file = Path.GetTempFileName();
        try
        {
            Program.WriteLockLosses(sim, file);
            var lines = File.ReadAllLines(file);
            Assert.Equal(2, lines.Length); // header + one row
            Assert.StartsWith("time,missileId,missileName", lines[0]);
            Assert.Contains("12.3", lines[1]);       // time (invariant: a dot, not a comma)
            Assert.Contains("PL-15-0090", lines[1]); // missile name
            Assert.Contains("1.5000", lines[1]);     // RCS (F4)
            Assert.Contains(",1,1,1,2,", lines[1]);  // jammed/alive/datalink = 1, alliedHolding = 2
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void WriteLockLosses_Is_A_No_Op_Without_A_File()
    {
        var sim = NewSim();
        Program.WriteLockLosses(sim, null); // must not throw
    }

    // --- WriteEvents -------------------------------------------------------------------

    [Fact]
    public void WriteEvents_Writes_The_Header_And_Two_Lines_Per_Event()
    {
        var sim = NewSim();
        sim.Events.Add(new SimEvent(1.0, SimEventType.Launch, "Blue 1 launches PL-15"));
        sim.Events.Add(new SimEvent(2.5, SimEventType.Kill, "Red 3 is destroyed"));

        var file = Path.GetTempFileName();
        try
        {
            Program.WriteEvents(sim, file);
            var lines = File.ReadAllLines(file);
            Assert.Equal(1 + 2 * 2, lines.Length); // header + two lines per event
            Assert.Equal("time,event", lines[0]);
            Assert.Equal("1.0", lines[1]);
            Assert.Equal("Launch|Blue 1 launches PL-15", lines[2]);
            Assert.Equal("2.5", lines[3]);
            Assert.Equal("Kill|Red 3 is destroyed", lines[4]);
        }
        finally { File.Delete(file); }
    }

    // --- PrintSummary ------------------------------------------------------------------

    [Fact]
    public void PrintSummary_Writes_The_Result_And_Faction_Strengths()
    {
        var sim = NewSim();
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(1000, 1000, 1000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(30000, 30000, 1000)));

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Program.PrintSummary(sim, null);
            var output = writer.ToString();
            Assert.Contains("Test", output); // the area name
            Assert.Contains("Blue: 1 surviving", output);
            Assert.Contains("Red: 1 surviving", output);
            Assert.Contains("Kills: 0", output);
        }
        finally { Console.SetOut(oldOut); }
    }

    // --- RunInteractive ----------------------------------------------------------------

    [Fact]
    public void RunInteractive_Quits_On_Q_And_Returns_Zero()
    {
        var sim = NewSim();
        var screen = new FakeScreen(redirected: true);
        var input = new FakeInput('q');

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var code = Program.RunInteractive(sim, null, null, screen, input);
            Assert.Equal(0, code);
            Assert.Contains("Test", writer.ToString()); // the summary printed to the console
        }
        finally { Console.SetOut(oldOut); }
    }

    // --- Fail --------------------------------------------------------------------------

    [Fact]
    public void Fail_Writes_To_Stderr_And_Returns_One()
    {
        var oldErr = Console.Error;
        var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            var code = Program.Fail("something went wrong");
            Assert.Equal(1, code);
            var output = writer.ToString();
            Assert.Contains("error: something went wrong", output);
            Assert.Contains("usage:", output);
        }
        finally { Console.SetError(oldErr); }
    }

    // --- SafeInt -----------------------------------------------------------------------

    [Fact]
    public void SafeInt_Returns_The_Value_Or_Minus_One_On_Throw()
    {
        Assert.Equal(42, Program.SafeInt(() => 42));
        Assert.Equal(-1, Program.SafeInt(() => throw new InvalidOperationException()));
    }

    // --- OpenDiagnostics ---------------------------------------------------------------

    [Fact]
    public void OpenDiagnostics_Returns_Null_When_The_Env_Var_Is_Not_Set()
    {
        var old = Environment.GetEnvironmentVariable("AIRCOMBAT_DIAG");
        Environment.SetEnvironmentVariable("AIRCOMBAT_DIAG", null);
        try
        {
            Assert.Null(Program.OpenDiagnostics());
        }
        finally { Environment.SetEnvironmentVariable("AIRCOMBAT_DIAG", old); }
    }

    [Fact]
    public void OpenDiagnostics_Opens_A_Writer_When_The_Env_Var_Is_Set()
    {
        var old = Environment.GetEnvironmentVariable("AIRCOMBAT_DIAG");
        var path = Path.GetTempFileName();
        Environment.SetEnvironmentVariable("AIRCOMBAT_DIAG", path);
        try
        {
            var writer = Program.OpenDiagnostics();
            Assert.NotNull(writer);
            writer!.Dispose();
            Assert.True(File.Exists(path));
        }
        finally
        {
            Environment.SetEnvironmentVariable("AIRCOMBAT_DIAG", old);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // --- CreateExporter ----------------------------------------------------------------

    [Fact]
    public void CreateExporter_Returns_Null_For_No_File()
    {
        Assert.Null(Program.CreateExporter(NewSim(), null));
    }

    [Fact]
    public void CreateExporter_Creates_A_Writer_For_A_File()
    {
        var file = Path.GetTempFileName();
        try
        {
            var exporter = Program.CreateExporter(NewSim(), file);
            Assert.NotNull(exporter);
            exporter!.Close(); // owns the writer; disposes it
            Assert.True(File.Exists(file));
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    // --- Fakes -------------------------------------------------------------------------

    /// <summary>A scripted <see cref="IInput"/>: returns the given keys in order, then reports none left.</summary>
    private sealed class FakeInput : IInput
    {
        private readonly Queue<char> _keys;
        public FakeInput(params char[] keys) => _keys = new Queue<char>(keys);
        public bool KeyAvailable => _keys.Count > 0;
        public char ReadKeyChar() => _keys.Dequeue();
    }

    /// <summary>
    /// A no-op <see cref="IScreen"/>. With <c>redirected</c> true the game loop skips the
    /// full-screen redraw (and the alternate screen), so every method is a safe no-op.
    /// </summary>
    private sealed class FakeScreen : IScreen
    {
        private readonly bool _redirected;
        public FakeScreen(bool redirected) => _redirected = redirected;
        public bool IsOutputRedirected => _redirected;
        public int WindowWidth => 110;
        public int WindowHeight => 24;
        public void Write(string text) { }
        public void Clear() { }
        public void SetCursorPosition(int left, int top) { }
        public void EnterAltScreen() { }
        public void LeaveAltScreen() { }
        public void Flush() { }
        public void SetCancelHandler(Action handler) { }
    }
}

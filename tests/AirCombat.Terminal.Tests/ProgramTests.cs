using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;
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
    [InlineData("f16vmig29")]
    [InlineData("spitfirevbf109")]
    [InlineData("f22vsu35")]
    public void CreateSim_Builds_Each_Scenario(string scenario)
    {
        var sim = Program.CreateSim(scenario, 1234, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(error);
        Assert.NotNull(sim);
        Assert.False(sim!.BattleOver); // a fresh battle is in progress
        Assert.True(sim.Aircraft.Count > 0);
    }

    [Fact]
    public void CreateSim_A_Unknown_Canonical_Scenario_Is_An_Error()
    {
        var sim = Program.CreateSim("f35vtyphoon", 1234, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(sim);
        Assert.NotNull(error);
        Assert.Contains("f35vtyphoon", error);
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

    // --- RunValidation -----------------------------------------------------------------

    [Fact]
    [Trait("Category", "Slow")]
    public void RunValidation_Two_Seeds_Prints_A_Report_And_Exits_One()
    {
        // With only 2 seeds the F-16vMiG-29 blue kill-rate band [2.048, 3.072] (the
        // T4.3(d) re-derivation) is unachievable (a 2-seed rate can only be 0, 0.5,
        // 1.0, 1.5, or 2.0 - all below the floor), so the exit code is 1 no matter how
        // the battles play out: this pins the report structure and the fail path, not
        // the balance. The full 100-seed matrix is the Slow canary in Core (unit e).
        var options = new CliOptions { Validate = true, Seeds = 2 };

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var code = Program.RunValidation(options);
            var output = writer.ToString();
            Assert.Equal(1, code);
            Assert.Contains("=== Validation matrix: 2 seeds per engagement ===", output);
            Assert.Contains("F-16 vs MiG-29 (BVR)", output);
            Assert.Contains("Spitfire Mk IX vs Bf 109 G-6 (dogfight)", output);
            Assert.Contains("F-22 vs Su-35S (stealth BVR)", output);
            Assert.Contains("FAIL", output);
            Assert.Contains("Out of band", output);
            // F0 (Track F): the endgame report section - the BVR legs have guided-missile
            // shots, so the section renders (the guns-only dogfight leg has no endgame
            // model and the section guard skips it - the honest output).
            Assert.Contains("Endgame (guided missiles", output);
        }
        finally { Console.SetOut(oldOut); }
    }

    // --- PrintVersion (E4) -------------------------------------------------------------

    [Fact]
    public void PrintVersion_Prints_The_Version_Line_And_Exits_Zero()
    {
        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var code = Program.PrintVersion();
            var output = writer.ToString();
            Assert.Equal(0, code);
            Assert.Contains("AirCombat.Terminal", output);
            // The version is the repo-wide BuildInfo value (Directory.Build.props),
            // not a hard-coded string - the CLI can't drift from the build.
            Assert.Contains(BuildInfo.Version, output);
        }
        finally { Console.SetOut(oldOut); }
    }

    // --- GateAgreementLine (T4.1c) -----------------------------------------------

    [Fact]
    public void GateAgreementLine_Formats_The_Predicted_Versus_Expired_Split()
    {
        // 80 shots the gate predicted would hit, 76 reached the target, 4 expired short:
        // a 5% disagreement. Invariant culture, like the rest of the report.
        var w = new WeaponOutcome(Shots: 100, Kills: 5, DamagingHits: 9, GatePredicted: 80, GateReached: 76);
        Assert.Equal(
            "Gate AIM-120D: 80 predicted, 76 reached, 4 expired short (5% disagreement)",
            Program.GateAgreementLine("AIM-120D", w));
    }

    [Fact]
    public void GateAgreementLine_Formats_Fractions_With_Decimals()
    {
        // 1 of 7 predictions expired short: 14.29% - the "0.##" format keeps two
        // significant decimals, invariant culture (a comma-decimal culture would not).
        var w = new WeaponOutcome(Shots: 7, Kills: 1, GatePredicted: 7, GateReached: 6);
        Assert.Equal(
            "Gate R-27: 7 predicted, 6 reached, 1 expired short (14.29% disagreement)",
            Program.GateAgreementLine("R-27", w));
    }

    [Fact]
    public void GateAgreementLine_Is_Null_When_The_Weapon_Made_No_Gate_Prediction()
    {
        // The gun is the fallback (no no-escape gate) and a force-launched canary shot
        // bypasses the gate: with nothing predicted there is nothing to report.
        var gun = new WeaponOutcome(Shots: 40_000, Kills: 3);
        Assert.Null(Program.GateAgreementLine("gun", gun));
    }

    // --- ResolveWeather ----------------------------------------------------------------

    [Theory]
    [InlineData("clear")]
    [InlineData("overcast")]
    [InlineData("storm")]
    [InlineData("clear-varying")]
    [InlineData("overcast-varying")]
    [InlineData("storm-varying")]
    [InlineData("front")]
    [InlineData("shear")]
    public void ResolveWeather_Known_Presets_Return_A_Weather(string name)
    {
        var weather = Program.ResolveWeather(name, null, out var error);
        Assert.Null(error);
        Assert.NotNull(weather);
    }

    [Fact]
    public void ResolveWeather_Storm_Is_Wetter_Than_Clear()
    {
        var storm = Program.ResolveWeather("storm", null, out _)!;
        var clear = Program.ResolveWeather("clear", null, out _)!;
        Assert.True(storm.Precipitation > clear.Precipitation);
    }

    [Fact]
    public void ResolveWeather_Unknown_Name_Is_An_Error()
    {
        var weather = Program.ResolveWeather("bogus", null, out var error);
        Assert.Null(weather);
        Assert.NotNull(error);
        Assert.Contains("bogus", error);
    }

    [Fact]
    public void ResolveWeather_Front_Scales_Its_Band_To_The_Area()
    {
        // The front's band is 10% of the theater (minimum 10 km): the same preset reads
        // plausibly on a 40 km skirmish box or a 400 km era map. Without an area, a fixed
        // 20 km band.
        var small = new BattleArea { Name = "small", Width = 40_000, Depth = 40_000, BlueBase = Vec3.Zero, RedBase = new Vec3(40_000, 40_000, 0) };
        var large = new BattleArea { Name = "large", Width = 400_000, Depth = 400_000, BlueBase = Vec3.Zero, RedBase = new Vec3(400_000, 400_000, 0) };
        Assert.Equal(10_000, Program.ResolveWeather("front", small, out _)!.FrontWidth, 9);
        Assert.Equal(40_000, Program.ResolveWeather("front", large, out _)!.FrontWidth, 9);
        Assert.Equal(20_000, Program.ResolveWeather("front", null, out _)!.FrontWidth, 9);
    }

    [Fact]
    public void ResolveWeather_The_Spatial_Presets_Are_Spatial()
    {
        var front = Program.ResolveWeather("front", null, out _)!;
        Assert.True(front.HasSpatialVariation);
        Assert.True(front.HasFront);
        var shear = Program.ResolveWeather("shear", null, out _)!;
        Assert.True(shear.HasSpatialVariation);
        Assert.False(shear.HasFront);
    }

    [Fact]
    public void CreateSim_Front_Weather_Builds_A_Spatial_Battle()
    {
        var sim = Program.CreateSim("skirmish", 1234, null, 1.0, 1.0, null, "front", out var error);
        Assert.Null(error);
        Assert.NotNull(sim);
        Assert.True(sim!.Weather.HasSpatialVariation);
        // The skirmish box is 40 km, so the front's band scales to 10 km.
        Assert.Equal(10_000, sim.Weather.FrontWidth, 9);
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

    // --- WriteEndgame (F0) -----------------------------------------------------------------

    [Fact]
    public void WriteEndgame_Writes_The_Header_And_A_Row_Per_Shot()
    {
        var sim = NewSim();
        // A guided-missile resolution (the full instrumentation) and a gun round (no
        // endgame model - every endgame cell is empty).
        sim.ShotRecords.Add(new Shot(
            Time: 12.3, WeaponName: "AIM-120D", LauncherId: 7, LauncherFaction: Faction.Blue,
            TargetId: 5, TargetFaction: Faction.Red, Outcome: ShotOutcome.Kill,
            Decoyed: false, GatePredictedHit: true, ClosestApproach: 12.5, LaunchTargetId: 5,
            Endgame: new Endgame(30.0, 4.0, Math.PI / 2, 600.0, 0.02, 0.55, false)));
        sim.ShotRecords.Add(new Shot(
            Time: 1.0, WeaponName: "gun", LauncherId: 1, LauncherFaction: Faction.Blue,
            TargetId: 2, TargetFaction: Faction.Red, Outcome: ShotOutcome.Hit,
            Decoyed: false, GatePredictedHit: false, ClosestApproach: 5.0));

        var file = Path.GetTempFileName();
        try
        {
            Program.WriteEndgame(sim, file);
            var lines = File.ReadAllLines(file);
            Assert.Equal(3, lines.Length); // header + one row per shot
            Assert.Equal(
                "time,weapon,launcherId,launcherFaction,targetId,targetFaction,outcome,decoyed,gatePredicted," +
                "closestApproach,launchTargetId,minDistance,targetPeakG,aspectDeg,closingSpeed,losRateDegS,pkAtFuze,pitbull",
                lines[0]);

            // The missile row: the angles in degrees (the record carries radians), the
            // Pk the roll was tested against, the pitbull flag - invariant culture.
            var missile = lines[1].Split(',');
            Assert.Equal(18, missile.Length);
            Assert.Equal("AIM-120D", missile[1]);
            Assert.Equal("Kill", missile[6]);
            Assert.Equal("12.5", missile[9]);
            Assert.Equal("30.0", missile[11]);  // closest approach over the flight (m)
            Assert.Equal("4", missile[12]);     // the target's peak G since launch
            Assert.Equal("90", missile[13]);    // aspect: π/2 rad -> 90°
            Assert.Equal("600", missile[14]);   // closing speed (m/s)
            Assert.Equal("1.1459", missile[15]); // LOS rate: 0.02 rad/s -> deg/s
            Assert.Equal("0.55", missile[16]);  // the Pk the fuze roll was tested against
            Assert.Equal("0", missile[17]);     // pitbull

            // The gun row: no endgame model - every endgame cell is empty.
            var gun = lines[2].Split(',');
            Assert.Equal(18, gun.Length);
            Assert.Equal("gun", gun[1]);
            Assert.Equal("Hit", gun[6]);
            for (var i = 11; i <= 17; i++)
                Assert.Equal("", gun[i]);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void WriteEndgame_Is_A_No_Op_Without_A_File()
    {
        var sim = NewSim();
        Program.WriteEndgame(sim, null); // must not throw
    }

    // --- WriteReplay / RunReplay (C6) ------------------------------------------------------

    [Fact]
    public void WriteReplay_Writes_A_Loadable_File()
    {
        var sim = NewSim();
        var options = new CliOptions { ScenarioName = "skirmish", Seed = 777 };

        var file = Path.GetTempFileName();
        try
        {
            var oldOut = Console.Out;
            Console.SetOut(new StringWriter());
            int code;
            try { code = Program.WriteReplay(sim, 42, options, file); }
            finally { Console.SetOut(oldOut); }

            Assert.Equal(0, code);
            var loaded = ReplayFile.Load(file);
            Assert.Equal(ReplayFile.CurrentFormat, loaded.Format);
            Assert.Equal("skirmish", loaded.Scenario);
            Assert.Equal(777, loaded.Seed);
            Assert.Equal(42, loaded.Ticks);
            Assert.Equal(BattleFingerprint.Of(sim), loaded.Fingerprint);
            Assert.True(loaded.Matches(sim));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void WriteReplay_Fails_On_An_Unwritable_Path()
    {
        var sim = NewSim();
        // A path under a directory that does not exist: the write fails, and the
        // failure is reported (exit code 1), not thrown as a raw stack trace.
        var bad = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "replay.acrep");

        var oldErr = Console.Error;
        Console.SetError(new StringWriter());
        try
        {
            Assert.Equal(1, Program.WriteReplay(sim, 0, new CliOptions(), bad));
        }
        finally { Console.SetError(oldErr); }
    }

    [Fact]
    public void RunReplay_Verifies_A_Recorded_Battle()
    {
        // The C6 acceptance: record a headless session, then replay it from the file
        // alone - the rebuilt battle must reproduce the recorded fingerprint.
        var seed = 4242;
        var sim = Program.CreateSim("skirmish", seed, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(error);
        for (var i = 0; i < 300; i++) sim!.Tick(0.1);

        var file = Path.GetTempFileName();
        try
        {
            var options = new CliOptions { ScenarioName = "skirmish", Seed = seed };
            var oldOut = Console.Out;
            var writer = new StringWriter();
            Console.SetOut(writer);
            int code;
            try
            {
                Program.WriteReplay(sim, 300, options, file);
                code = Program.RunReplay(file);
            }
            finally { Console.SetOut(oldOut); }

            Assert.Equal(0, code);
            var output = writer.ToString();
            Assert.Contains("REPLAY VERIFIED", output);
            Assert.Contains(BattleFingerprint.Of(sim), output); // recorded == replayed
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void RunReplay_Verifies_A_Recorded_Manual_Session()
    {
        // M1: a session with a player jet - manual flight values, a weapon command, and
        // a release - records its input log into the replay file (format 2), and the
        // replay re-applies it tick for tick, reproducing the recorded fingerprint.
        var seed = 4242;
        var sim = Program.CreateSim("skirmish", seed, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(error);
        var jet = sim!.Aircraft.First(x => x.Faction == Faction.Blue);
        var pilot = sim.GetPilot(jet.Id)!;

        for (var t = 1; t <= 200; t++)
        {
            if (t == 1) pilot.Manual = new ManualInput { Turn = 0.2, Climb = 3, Throttle = 0.9 };
            if (t == 40) pilot.QueueCommand(ManualCommandKind.CycleTarget);
            if (t == 41) pilot.QueueCommand(ManualCommandKind.FireGun);
            if (t == 80) pilot.Manual = null; // release: the jet is the AI's again
            sim.Tick(0.1);
        }
        Assert.NotEmpty(sim.InputLog); // the session recorded its intent

        var file = Path.GetTempFileName();
        try
        {
            var options = new CliOptions { ScenarioName = "skirmish", Seed = seed };
            var oldOut = Console.Out;
            var writer = new StringWriter();
            Console.SetOut(writer);
            int code;
            try
            {
                Program.WriteReplay(sim, 200, options, file);
                code = Program.RunReplay(file);
            }
            finally { Console.SetOut(oldOut); }

            Assert.Equal(0, code);
            var output = writer.ToString();
            Assert.Contains("REPLAY VERIFIED", output);
            Assert.Contains(BattleFingerprint.Of(sim), output); // recorded == replayed

            // The file carries the session's input log (format 2), not just the header.
            var loaded = ReplayFile.Load(file);
            Assert.Equal(2, ReplayFile.CurrentFormat);
            Assert.NotEmpty(loaded.Inputs);
            Assert.Contains(loaded.Inputs, e => e.Commands.Count > 0);
            Assert.Contains(loaded.Inputs, e => e.Flight.Any(f => !f.Manual)); // the release
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void RunReplay_Fails_On_A_Mismatched_Battle()
    {
        // Edit the file's seed: the replay rebuilds a *different* battle (the same
        // cross-seed divergence the determinism canary pins), which must not verify.
        var seed = 4242;
        var sim = Program.CreateSim("skirmish", seed, null, 1.0, 1.0, null, null, out var error);
        Assert.Null(error);
        for (var i = 0; i < 300; i++) sim!.Tick(0.1);

        var file = Path.GetTempFileName();
        try
        {
            var options = new CliOptions { ScenarioName = "skirmish", Seed = seed };
            var oldOut = Console.Out;
            var oldErr = Console.Error;
            var writer = new StringWriter();
            Console.SetOut(writer);
            Console.SetError(writer);
            int code;
            try
            {
                Program.WriteReplay(sim, 300, options, file);
                var tampered = ReplayFile.Load(file) with { Seed = seed + 1 };
                tampered.Save(file); // the tamper: a different seed is a different battle
                code = Program.RunReplay(file);
            }
            finally { Console.SetOut(oldOut); Console.SetError(oldErr); }

            Assert.Equal(1, code);
            Assert.Contains("REPLAY MISMATCH", writer.ToString());
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void RunReplay_Fails_On_A_Corrupt_File()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "not json{");
            var oldErr = Console.Error;
            Console.SetError(new StringWriter());
            try { Assert.Equal(1, Program.RunReplay(file)); }
            finally { Console.SetError(oldErr); }
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void RunReplay_Fails_On_A_Missing_File()
    {
        var missing = Path.Combine(Path.GetTempPath(), "no-such-replay-" + Guid.NewGuid().ToString("N") + ".acrep");
        var oldErr = Console.Error;
        Console.SetError(new StringWriter());
        try { Assert.Equal(1, Program.RunReplay(missing)); }
        finally { Console.SetError(oldErr); }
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

    // --- BattleSummary (the end-of-battle weapon summary) ----------------------

    /// <summary>An aircraft with a distinct callsign (the fixture's default is the
    /// faction name, which would make the summary's launcher/target columns unreadable
    /// in the assertions - the same inline construction CultureRobustnessTests uses).</summary>
    private static Aircraft NewNamedAircraft(BattleSimulation sim, Faction faction, string callsign, Vec3 pos) =>
        new(sim.NextId())
        {
            Callsign = callsign,
            Faction = faction,
            Model = ConvModel(),
            Loadout = new Loadout(),
            Pos = pos,
            Heading = 0,
            Speed = 300,
            Fuel = 2_000,
        };

    [Fact]
    public void PrintSummary_Prints_The_Weapon_Summary_Sections()
    {
        var sim = NewSim();
        var blue = NewNamedAircraft(sim, Faction.Blue, "Viper 1", new Vec3(1000, 1000, 1000));
        var red = NewNamedAircraft(sim, Faction.Red, "Raven 1", new Vec3(2000, 2000, 1000));
        sim.Aircraft.Add(blue);
        sim.Aircraft.Add(red);
        // A missile kill fired from 24.3 km (a fuze outcome: the closest column is the
        // swept gate distance the Pk was tested against - 5 m, not the flight minimum;
        // the damage column carries the structural delta the kill removed - 0.73 here,
        // a finished wounded jet) and a gun hit (no launch range, no endgame model).
        sim.ShotRecords.Add(new Shot(
            Time: 171.5, WeaponName: "AIM-120D", LauncherId: blue.Id, LauncherFaction: Faction.Blue,
            TargetId: red.Id, TargetFaction: Faction.Red, Outcome: ShotOutcome.Kill,
            Decoyed: false, GatePredictedHit: true, ClosestApproach: 5.0, LaunchTargetId: red.Id,
            Endgame: new Endgame(7.0, 3.0, Math.PI / 2, 600.0, 0.02, 0.55, false),
            LaunchRange: 24_300, Damage: 0.73));
        sim.ShotRecords.Add(new Shot(
            Time: 1.0, WeaponName: "gun", LauncherId: blue.Id, LauncherFaction: Faction.Blue,
            TargetId: red.Id, TargetFaction: Faction.Red, Outcome: ShotOutcome.Hit,
            Decoyed: false, GatePredictedHit: false, ClosestApproach: 8.0));

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Program.PrintSummary(sim, null);
            var output = writer.ToString();

            // The performance table: the weapons that fired, with their Pk.
            Assert.Contains("Weapon performance:", output);
            Assert.Contains("AIM-120D", output);
            Assert.Contains("gun", output);

            // The missile log: the clock (T+02:51.5 for 171.5 s), the participants by
            // name, the outcome, the launch range in km, the gate distance in m, the
            // damage column (the structural delta the kill removed), and the terminal Pk
            // note. The gun round is NOT in the log (it has its own aggregate below).
            Assert.Contains("Missile shots (1):", output);
            Assert.Contains("T+02:51.5", output);
            Assert.Contains("AIM-120D", output);
            Assert.Contains("Viper 1", output);
            Assert.Contains("Raven 1", output);
            Assert.Contains("Kill", output);
            Assert.Contains("24.3 km", output);
            Assert.Contains("5 m", output);
            Assert.Contains("0.73", output); // the damage column
            Assert.Contains("dmg", output);  // the column header
            Assert.Contains("Pk 0.55", output);

            // The gun aggregate and the kill tally.
            Assert.Contains("Gun fire (by launcher):", output);
            Assert.Contains("Kills by launcher:", output);
            Assert.Contains("AIM-120D", output); // the tally's weapon breakdown
        }
        finally { Console.SetOut(oldOut); }
    }

    [Fact]
    public void PrintSummary_Prints_No_Weapon_Summary_When_Nothing_Fired()
    {
        var sim = NewSim(); // no shot records: the summary's weapon sections are silent

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Program.PrintSummary(sim, null);
            var output = writer.ToString();
            Assert.DoesNotContain("Weapon performance:", output);
            Assert.DoesNotContain("Missile shots", output);
            Assert.DoesNotContain("Gun fire", output);
            Assert.DoesNotContain("Kills by launcher", output);
        }
        finally { Console.SetOut(oldOut); }
    }

    [Fact]
    public void PrintSummary_Omits_The_Missile_Log_For_A_Guns_Only_Battle()
    {
        var sim = NewSim();
        var blue = NewNamedAircraft(sim, Faction.Blue, "Viper 1", new Vec3(1000, 1000, 1000));
        var red = NewNamedAircraft(sim, Faction.Red, "Raven 1", new Vec3(2000, 2000, 1000));
        sim.Aircraft.Add(blue);
        sim.Aircraft.Add(red);
        sim.ShotRecords.Add(new Shot(
            Time: 1.0, WeaponName: "gun", LauncherId: blue.Id, LauncherFaction: Faction.Blue,
            TargetId: red.Id, TargetFaction: Faction.Red, Outcome: ShotOutcome.Kill,
            Decoyed: false, GatePredictedHit: false, ClosestApproach: 8.0));

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Program.PrintSummary(sim, null);
            var output = writer.ToString();
            Assert.DoesNotContain("Missile shots", output); // a guns-only battle: no missile log
            Assert.Contains("Weapon performance:", output); // the gun still tallies
            Assert.Contains("Gun fire (by launcher):", output);
            Assert.Contains("Kills by launcher:", output);
        }
        finally { Console.SetOut(oldOut); }
    }

    [Fact]
    public void PrintSummary_Flags_A_Decoyed_Shot_And_A_Pitbull_Guidance_Loss()
    {
        var sim = NewSim();
        var blue = NewNamedAircraft(sim, Faction.Blue, "Viper 1", new Vec3(1000, 1000, 1000));
        var red = NewNamedAircraft(sim, Faction.Red, "Raven 1", new Vec3(2000, 2000, 1000));
        sim.Aircraft.Add(blue);
        sim.Aircraft.Add(red);
        // A missile decoyed and expiring: the notes carry the decoy + pitbull flags,
        // the closest column is the flight minimum (a flyout failure), and the launch
        // range was never recorded (a missile built outside a launch path).
        sim.ShotRecords.Add(new Shot(
            Time: 1.0, WeaponName: "AIM-120D", LauncherId: blue.Id, LauncherFaction: Faction.Blue,
            TargetId: red.Id, TargetFaction: Faction.Red, Outcome: ShotOutcome.Expired,
            Decoyed: true, GatePredictedHit: true, ClosestApproach: null, LaunchTargetId: red.Id,
            Endgame: new Endgame(500.0, 1.0, null, null, null, null, true)));

        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            Program.PrintSummary(sim, null);
            var output = writer.ToString();
            Assert.Contains("decoy", output);
            Assert.Contains("pitbull", output);
            Assert.Contains("500 m", output); // the flight minimum, not the resolution distance
            Assert.Contains("Expired", output);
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

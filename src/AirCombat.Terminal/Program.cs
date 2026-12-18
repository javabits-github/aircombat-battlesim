using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.TacView;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;

namespace AirCombat.Terminal;

/// <summary>
/// Terminal front-end for the battle simulation: an isometric ASCII renderer, keyboard
/// command input, and a fixed-timestep game loop. Run with <c>--non-interactive</c> to
/// play out a battle headless and print a summary (for CI / verification).
/// </summary>
internal static class Program
{
    private const int FrameWidth = 110;
    private const double Tick = 0.1; // sim seconds per tick

    private static int Main(string[] args)
    {
        // Render the console in UTF-8 so the renderer's glyphs (·, °, —) show correctly on
        // a legacy cp437 console, where they would otherwise print as '?'. Guarded: on some
        // consoles (a redirected pipe with a fixed code page, certain terminal emulators)
        // setting the encoding throws - in that case keep the console's default encoding.
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* keep the console default */ }

        var (options, parseError) = Cli.Parse(args);
        if (options is null) return Fail(parseError ?? "invalid arguments");

        // E4: --version short-circuits - a pure-information flag (print the build
        // version, exit 0) that combines with anything without changing the run.
        if (options.ShowVersion) return PrintVersion();

        // C6 replay/record guards: a replay file is a headless battle session, so it
        // cannot combine with the validation harness or with recording, and recording
        // needs a headless run. (M1 updated the rationale, not the guard: the input log
        // now records every player-intent channel the seam exposes - including the orders
        // the interactive keyboard issues via SetOrder - but the terminal's controls are
        // not wired to the seam's flight/weapon channels, so an interactive session is
        // not a seam-driven session; the front-end tracks land that wiring.)
        if (options.Validate && (options.RecordFile is not null || options.ReplayFile is not null))
            return Fail("--validate cannot be combined with --record or --replay");
        if (options.RecordFile is not null && options.ReplayFile is not null)
            return Fail("--record and --replay are mutually exclusive");
        if (options.RecordFile is not null && !options.NonInteractive)
            return Fail("--record requires --non-interactive: a replay file captures the headless battle, " +
                        "but the terminal's interactive controls are not wired to the manual-flight seam");

        // Replay (C6) runs instead of a battle: rebuild the recorded battle from its
        // file and verify it reproduced byte-for-byte.
        if (options.ReplayFile is { } replayPath)
            return RunReplay(replayPath);

        // The validation matrix (T3.5) runs instead of a battle: each canonical
        // engagement over the seed count, compared to its documented bands.
        if (options.Validate)
            return RunValidation(options);

        var sim = CreateSim(options.ScenarioName, options.Seed, options.MapPath, options.Scale, options.LaunchPct, options.SensorPct, options.WeatherName, out var scenarioError);
        if (scenarioError != null) return Fail(scenarioError);

        // Optional TacView (ACMI) export: an observer that records the battle to a file
        // so it can be replayed in the free TacView 3D viewer.
        var exporter = CreateExporter(sim, options.TacviewFile);

        if (options.NonInteractive)
        {
            var ticks = 0;
            while (!sim.BattleOver && (options.MaxTicks == null || ticks < options.MaxTicks))
            {
                sim.Tick(Tick);
                exporter?.Update();
                ticks++;
            }
            exporter?.Close();
            WriteLockLosses(sim, options.LockLossFile);
            WriteEvents(sim, options.EventsFile);
            WriteEndgame(sim, options.EndgameFile);
            if (options.RecordFile is { } recordPath)
            {
                var recordCode = WriteReplay(sim, ticks, options, recordPath);
                if (recordCode != 0) return recordCode;
            }
            PrintSummary(sim, options.TacviewFile);
            return 0;
        }

        var code = RunInteractive(sim, exporter, options.TacviewFile, new ConsoleScreen(), new ConsoleInput());
        exporter?.Close();
        return code;
    }

    /// <summary>
    /// Creates a TacView exporter for the given file path, or null if no path was given.
    /// The exporter owns (and will dispose) its writer.
    /// </summary>
    internal static TacViewExporter? CreateExporter(BattleSimulation sim, string? file)
    {
        if (file == null) return null;
        var writer = new StreamWriter(file, append: false, Encoding.UTF8);
        return new TacViewExporter(sim, writer, ownsWriter: true);
    }

    /// <summary>
    /// Format a number with the invariant culture (a "." decimal separator) so the CSV
    /// analysis files are parseable regardless of the host's locale - a comma-decimal
    /// culture (de, fr, ...) would otherwise write "1234,5", which a CSV reader splits into
    /// two fields and corrupts the file.
    /// </summary>
    private static string Inv(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes the battle's midcourse datalink lock losses (the cause factors for each
    /// pitbull transition) to a CSV file, for analysis. No-op if no path was given. The
    /// columns are the <see cref="AirCombat.Core.LockLoss"/> fields; booleans are written
    /// as 1/0. Numbers use the invariant culture (see <see cref="Inv"/>).
    /// </summary>
    internal static void WriteLockLosses(BattleSimulation sim, string? file)
    {
        if (file == null) return;
        using var writer = new StreamWriter(file, append: false, Encoding.UTF8);
        writer.WriteLine("time,missileId,missileName,launcherId,launcherName,targetId,targetName," +
            "distToLauncher,launcherRadarRange,targetRcs,effectiveRadarRange,jammed,launcherAlive," +
            "hasDataLink,alliedHolding,nearestAllyDist,estimateAge,estimateError,missileDistToTarget,missileAge,missileState");
        foreach (var l in sim.LockLosses)
        {
            writer.WriteLine(
                $"{Inv(l.Time, "F1")},{l.MissileId},{l.MissileName},{l.LauncherId},{l.LauncherName},{l.TargetId},{l.TargetName}," +
                $"{Inv(l.DistToLauncher, "F0")},{Inv(l.LauncherRadarRange, "F0")},{Inv(l.TargetRcs, "F4")},{Inv(l.EffectiveRadarRange, "F0")}," +
                $"{(l.Jammed ? 1 : 0)},{(l.LauncherAlive ? 1 : 0)},{(l.HasDataLink ? 1 : 0)},{l.AlliedHolding}," +
                $"{Inv(l.NearestAllyDist, "F0")},{Inv(l.EstimateAge, "F2")},{Inv(l.EstimateError, "F0")},{Inv(l.MissileDistToTarget, "F0")},{Inv(l.MissileAge, "F1")},{l.MissileState}");
        }
    }

    /// <summary>
    /// Writes the battle's full event stream to a CSV file, for outcome analysis. No-op
    /// if no path was given. Each event is two lines (the time, then <c>Type|Message</c>)
    /// so the file stays readable and greppable.
    /// </summary>
    internal static void WriteEvents(BattleSimulation sim, string? file)
    {
        if (file == null) return;
        using var writer = new StreamWriter(file, append: false, Encoding.UTF8);
        writer.WriteLine("time,event");
        foreach (var e in sim.Events)
        {
            writer.WriteLine(Inv(e.Time, "F1"));
            writer.WriteLine($"{e.Type}|{e.Message}");
        }
    }

    /// <summary>
    /// Writes the battle's endgame instrumentation (F0) to a CSV file - one row per weapon
    /// shot: the shot's outcome and the endgame geometry behind it (closest approach, target
    /// peak G, aspect, closing speed, LOS rate, the Pk the fuze roll was tested against,
    /// pitbull). The per-shot evidence the endgame report (<see cref="EndgameReport"/>)
    /// aggregates - the drill-down behind its medians. No-op if no path was given. Angles
    /// are degrees (the <see cref="Endgame"/> record carries radians); numbers use the
    /// invariant culture. An empty cell is "not measurable": a gun round or a bomb carries
    /// no endgame model, and a geometry field is null when no target survived to resolution.
    /// </summary>
    internal static void WriteEndgame(BattleSimulation sim, string? file)
    {
        if (file == null) return;
        using var writer = new StreamWriter(file, append: false, Encoding.UTF8);
        writer.WriteLine("time,weapon,launcherId,launcherFaction,targetId,targetFaction,outcome,decoyed,gatePredicted," +
            "closestApproach,launchTargetId,minDistance,targetPeakG,aspectDeg,closingSpeed,losRateDegS,pkAtFuze,pitbull");
        foreach (var s in sim.ShotRecords)
        {
            var e = s.Endgame;
            writer.WriteLine(string.Join(',',
                Inv(s.Time, "F1"), s.WeaponName, s.LauncherId.ToString(), s.LauncherFaction.ToString(),
                s.TargetId?.ToString() ?? "", s.TargetFaction?.ToString() ?? "", s.Outcome.ToString(),
                s.Decoyed ? "1" : "0", s.GatePredictedHit ? "1" : "0",
                Cell(s.ClosestApproach, "F1"), s.LaunchTargetId?.ToString() ?? "",
                Cell(e?.MinDistance, "F1"), Cell(e?.TargetPeakG, "0.##"),
                Cell(e?.Aspect is { } asp ? asp * 180 / Math.PI : null, "0.#"),
                Cell(e?.ClosingSpeed, "0.#"),
                Cell(e?.LosRate is { } lr ? lr * 180 / Math.PI : null, "0.####"),
                Cell(e?.PkAtFuze, "0.####"),
                e is null ? "" : e.WentPitbull ? "1" : "0"));
        }

        static string Cell(double? v, string fmt) => v is { } x ? Inv(x, fmt) : "";
    }

    /// <summary>
    /// Records a replay file (C6) for the battle that just ran: the seed + input log
    /// that rebuilds it (scenario, seed, map, weather, the tuning knobs) plus the
    /// recorded outcome fingerprint. Replaying it (<c>--replay</c>) re-runs the battle
    /// from those inputs and verifies the fingerprint - the battle reproduced
    /// byte-for-byte. Returns 0 on success, 1 (via <see cref="Fail"/>) if the file
    /// cannot be written.
    /// </summary>
    internal static int WriteReplay(BattleSimulation sim, int ticksRun, CliOptions options, string path)
    {
        try
        {
            var replay = ReplayFile.From(sim, ticksRun, options.ScenarioName, options.Seed,
                options.MapPath, options.Scale, options.LaunchPct, options.SensorPct, options.WeatherName);
            replay.Save(path);
            Console.WriteLine($"recorded replay to {path} (seed {options.Seed}, {replay.EventCount} events, " +
                              $"fingerprint {replay.Fingerprint})");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"could not write the replay file '{path}': {ex.Message}");
        }
    }

    /// <summary>
    /// Replays a recorded battle session (C6): loads the replay file, rebuilds the
    /// battle from its recorded inputs (the same <see cref="CreateSim"/> path a normal
    /// run uses), re-runs it for the recorded number of ticks, and verifies the battle
    /// reproduced byte-for-byte - the recomputed <see cref="BattleFingerprint"/> equals
    /// the recorded one. Returns 0 when verified, 1 otherwise (so CI can gate on it).
    /// The replay always runs headless and prints the standard summary; the
    /// battle-shaping CLI flags are ignored - the file's inputs govern.
    /// </summary>
    internal static int RunReplay(string path)
    {
        ReplayFile replay;
        try
        {
            replay = ReplayFile.Load(path);
        }
        catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException)
        {
            return Fail($"could not load the replay file '{path}': {ex.Message}");
        }

        Console.WriteLine($"=== Replay: {path} ===");
        Console.WriteLine($"recorded inputs: scenario {replay.Scenario}, seed {replay.Seed}, map {replay.Map ?? "-"}, " +
                          $"weather {replay.Weather ?? "-"}, scale {Inv(replay.Scale, "0.####")}, " +
                          $"launch-pct {Inv(replay.LaunchPct, "0.####")}, " +
                          $"sensor-pct {(replay.SensorPct is { } pct ? Inv(pct, "0.####") : "-")}");
        Console.WriteLine($"recorded outcome: {replay.Ticks} ticks ({Inv(replay.SimSeconds, "0.#")} s), " +
                          $"{replay.EventCount} events, result '{replay.Result ?? "-"}'");
        Console.WriteLine($"recorded fingerprint: {replay.Fingerprint}");

        var sim = CreateSim(replay.Scenario, replay.Seed, replay.Map, replay.Scale,
            replay.LaunchPct, replay.SensorPct, replay.Weather, out var error);
        if (sim is null)
            return Fail(error ?? $"could not rebuild the '{replay.Scenario}' battle for the replay");

        // M1: re-apply the recorded player inputs (format 2) at the tick boundaries they
        // were issued - the replayed session feeds the sim the same intent the session
        // carried (manual flight, weapon commands, orders), then runs the tick. An
        // AI-driven replay has no entries and the loop is untouched.
        var ticks = 0;
        var inputIndex = 0;
        while (!sim.BattleOver && ticks < replay.Ticks)
        {
            while (inputIndex < replay.Inputs.Count && replay.Inputs[inputIndex].Tick == ticks + 1)
            {
                sim.ApplyInputs(replay.Inputs[inputIndex]);
                inputIndex++;
            }
            sim.Tick(Tick);
            ticks++;
        }

        var fingerprint = BattleFingerprint.Of(sim);
        Console.WriteLine($"replayed: {ticks} ticks ({Inv(sim.Time, "0.#")} s), {sim.Events.Count} events, " +
                          $"result '{sim.Result ?? "-"}'");
        Console.WriteLine($"replayed fingerprint: {fingerprint}");

        if (fingerprint != replay.Fingerprint)
        {
            Console.WriteLine("REPLAY MISMATCH — the battle did not reproduce: the inputs, the data files, " +
                              "or the build changed since the session was recorded.");
            return 1;
        }

        Console.WriteLine("REPLAY VERIFIED — the battle reproduced byte-for-byte.");
        PrintSummary(sim);
        return 0;
    }

    /// <summary>
    /// Build the simulation for the requested scenario. <c>skirmish</c> is the built-in
    /// two-squadron dogfight (the Fencer, loaded from <c>data/aircraft</c>); the multi-type
    /// era battles (<c>modern</c>, <c>wwii</c>, <c>coldwar</c>) load the data-driven roster
    /// from <c>data/aircraft</c> and field the era's airframes in a balanced Blue/Red split.
    /// An optional <c>mapPath</c> (a <c>--map</c> file) overrides the scenario's map - e.g.
    /// a heightmap from <c>data/maps</c> - so the battle runs over real terrain.
    /// </summary>
    internal static BattleSimulation CreateSim(string scenarioName, int seed, string? mapPath, double scale, double launchPct, double? sensorPct, string? weatherName, out string? error)
    {
        Scenario? scenario;
        switch (scenarioName)
        {
            case "skirmish":
                scenario = CreateSkirmishScenario(seed, out error);
                break;
            case "modern":
                scenario = CreateModernScenario(seed, scale, out error);
                break;
            case "wwii":
                scenario = CreateWWIIScenario(seed, scale, out error);
                break;
            case "coldwar":
                scenario = CreateColdWarScenario(seed, scale, out error);
                break;
            case "f16vmig29":
            case "spitfirevbf109":
            case "f22vsu35":
            case "fa18fvsurfacegroup":
                scenario = CreateCanonicalScenario(scenarioName, seed, out error);
                break;
            default:
                scenario = null;
                error = $"unknown scenario '{scenarioName}' (expected 'skirmish', 'modern', 'wwii', 'coldwar', " +
                        "'f16vmig29', 'spitfirevbf109', 'f22vsu35', or 'fa18fvsurfacegroup')";
                break;
        }

        if (scenario == null)
            return null!;

        // Apply the base launch aggressiveness (a no-op at the default 1.0). Each pilot's
        // own fraction is derived from this base with a small per-pilot spread in Build.
        if (launchPct != 1.0)
            scenario = scenario.WithLaunchPct(launchPct);

        // Apply the base sensor-range gate if the user gave one (null = keep the
        // scenario's default of 0.95; 1.0 = explicitly no gate). Each pilot's own
        // fraction is derived from this base with a small per-pilot spread in Build.
        if (sensorPct is { } pct)
            scenario = scenario.WithSensorPct(pct);

        // Optional map override: load a map file and use it as the battle area. The
        // scenario's unit placements scale proportionally to the map's size (see
        // Scenario.WithArea), so a 400x400 map spreads the battle out instead of
        // clustering both teams in one corner. This runs before the weather override so a
        // spatial preset (a front) scales its band to the map that will actually be used.
        if (mapPath != null)
        {
            try
            {
                scenario = scenario.WithArea(MapLoader.Load(ResolveMapPath(mapPath)));
            }
            catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException)
            {
                error = $"could not load map '{mapPath}': {ex.Message}";
                return null!;
            }
        }

        // Optional weather override (a --weather preset). Null = keep the scenario's default
        // (clear). A *-varying* preset makes the conditions change over the battle; the
        // spatial presets (front, shear) scale to the battle area (the front's band is
        // 10% of the map, minimum 10 km).
        if (weatherName is { } wn)
        {
            var weather = ResolveWeather(wn, scenario.Area, out var weatherError);
            if (weather is null)
            {
                error = weatherError;
                return null!;
            }
            scenario = scenario.WithWeather(weather);
        }

        // Load the missile catalog from data/missiles (data-driven weapons). If the
        // directory is missing, fall back to the built-in catalog so the sim still runs.
        try
        {
            scenario = scenario.WithMissileCatalog(MissileTypeLoader.LoadDirectory(LocateMissilesDataDir()));
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            Console.Error.WriteLine($"warning: could not load the missile data directory ({ex.Message}); using built-in missiles");
        }

        error = null;
        return scenario.Build();
    }

    /// <summary>
    /// Run the T3.5 validation matrix instead of a battle: each canonical engagement over
    /// <see cref="CliOptions.Seeds"/> seeds, the aggregate compared to its documented bands
    /// (<c>ValidationBands</c>), a report per engagement. Returns 0 when every engagement
    /// is in band, 1 otherwise (so CI / a pre-merge check can gate on it).
    /// </summary>
    internal static int RunValidation(CliOptions options)
    {
        // The roster and the missile catalog come from the repo's data directory (Core is
        // location-agnostic and never resolves data/ itself). The engagements need the
        // named airframes, so a missing aircraft directory is a hard error; a missing
        // missile directory falls back to the built-in catalog (the airframes' named
        // weapons resolve to the closest built-ins, so the battle still runs).
        IReadOnlyDictionary<string, AircraftModel> roster;
        try
        {
            roster = AircraftModelLoader.LoadDirectory(LocateAircraftDataDir());
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            return Fail($"could not load the aircraft data directory: {ex.Message}");
        }

        MissileCatalog catalog;
        try
        {
            catalog = MissileTypeLoader.LoadDirectory(LocateMissilesDataDir());
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            Console.Error.WriteLine($"warning: could not load the missile data directory ({ex.Message}); using built-in missiles");
            catalog = MissileCatalog.Default;
        }

        Console.WriteLine($"=== Validation matrix: {options.Seeds} seeds per engagement ===");
        var allPass = true;
        var anchorTotal = 0;
        var anchorPass = 0;
        foreach (var engagement in CanonicalEngagements.All)
        {
            var sw = Stopwatch.StartNew();
            var aggregate = ValidationMatrix.Run(engagement, roster, catalog, options.Seeds, mapLoader: LoadMap);
            sw.Stop();

            Console.WriteLine();
            Console.WriteLine($"{engagement.DisplayName}  ({options.Seeds} seeds, {sw.Elapsed.TotalSeconds:F0}s)");
            Console.WriteLine(
                $"  Kills: Blue {aggregate.BlueKills} / Red {aggregate.RedKills}   ratio {Inv(aggregate.KillRatio, "0.##")}   " +
                $"battles {aggregate.BlueWins}W / {aggregate.RedWins}L / {aggregate.Ties}T   decisive ends {aggregate.DecisiveEnds}");
            if (aggregate.BlueShipsSunk > 0 || aggregate.RedShipsSunk > 0)
                Console.WriteLine(
                    $"  Ships sunk: Blue {aggregate.BlueShipsSunk} / Red {aggregate.RedShipsSunk}   " +
                    $"ship kill rate {Inv(aggregate.BlueShipKillRate, "0.###")}/battle");
            Console.WriteLine(
                $"  Survivors: Blue {aggregate.BlueSurvivors} / Red {aggregate.RedSurvivors}   " +
                $"crashes {aggregate.BlueCrashes} / {aggregate.RedCrashes}   landed {aggregate.BlueLanded} / {aggregate.RedLanded}   " +
                $"median time-to-first-kill {(aggregate.MedianTimeToFirstKill is { } m ? Inv(m, "0.#") + " s" : "n/a (no kills)")}");
            foreach (var (name, w) in aggregate.Weapons.OrderBy(w => w.Key))
            {
                Console.WriteLine($"  Pk {name}: {Inv(w.Pk, "0.###")} ({w.Kills}/{w.Shots})");
                var gate = GateAgreementLine(name, w);
                if (gate is { } line)
                    Console.WriteLine($"  {line}");
            }

            // F0 (Track F): the endgame report - why the shots missed, per weapon. The
            // measurement F1-F4's abort/escalate clauses are keyed to. Guided missiles
            // only: guns and bombs carry no endgame model (a guns-only engagement - the
            // WWII leg - reports nothing here, which is the honest output).
            var endgame = EndgameReport.From(aggregate.ShotRecords);
            if (endgame.TotalShots > 0)
            {
                Console.WriteLine("  Endgame (guided missiles; guns/bombs carry no endgame model):");
                foreach (var line in EndgameReport.Render(endgame))
                    Console.WriteLine($"  {line}");
            }
            Console.WriteLine();

            // T4.1e: the two check groups, anchors first. The external anchors are the
            // primary reference (published/historical); the regression guard (the
            // measured-baseline bands) is what gates a merge, so it drives the exit code.
            var anchorChecks = ValidationMatrix.CheckAnchors(aggregate);
            Console.WriteLine("  External anchors (published references):");
            foreach (var check in anchorChecks)
            {
                Console.WriteLine($"    {check.Describe()}");
                anchorTotal++;
                if (check.Pass) anchorPass++;
            }

            var checks = ValidationMatrix.Check(aggregate);
            Console.WriteLine("  Regression guard (measured baseline):");
            foreach (var check in checks)
                Console.WriteLine($"    {check.Describe()}");

            if (!checks.All(c => c.Pass))
                allPass = false;
        }

        Console.WriteLine();
        Console.WriteLine(allPass
            ? "All engagements in band."
            : "Out of band — see the FAIL lines above.");
        Console.WriteLine($"External anchors: {anchorPass}/{anchorTotal} checks in range — " +
            (anchorPass == anchorTotal
                ? "the measured model sits inside every published reference."
                : "the known gap to published references (the T4.3 work; the Tier 4 exit criterion)."));
        return allPass ? 0 : 1;
    }

    /// <summary>
    /// The per-weapon gate/flyout agreement line (T4.1c): how many shots the no-escape
    /// fire gate predicted would hit, how many actually reached the target (the proximity
    /// fuze gate - a <c>Miss</c> counts as reached: the gate predicts an intercept, not a
    /// Pk roll), and how many expired short - the disagreement that drives the gate's
    /// calibration. Null for a weapon that made no gate prediction (the gun fallback and
    /// force-launched canary shots): with nothing predicted there is nothing to agree or
    /// disagree with. Invariant culture, like the rest of the report.
    /// </summary>
    internal static string? GateAgreementLine(string weapon, WeaponOutcome w)
    {
        if (w.GatePredicted == 0 || w.GateDisagreement is not { } d) return null;
        return $"Gate {weapon}: {w.GatePredicted} predicted, {w.GateReached} reached, " +
               $"{w.GateExpiredShort} expired short ({Inv(100 * d, "0.##")}% disagreement)";
    }

    /// <summary>
    /// Resolve a <c>--weather</c> preset name to a <see cref="Weather"/>. The static presets
    /// (<c>clear</c>, <c>overcast</c>, <c>storm</c>) are the historical fixed conditions; the
    /// <c>*-varying</c> presets make the conditions oscillate over the battle clock; the
    /// spatial presets (<c>front</c>, <c>shear</c>) make the conditions vary across the map
    /// and with altitude (T3.3). <paramref name="area"/> (the battle area) scales the
    /// front's band to the theater; null = a fixed 20 km band. Returns null and an error
    /// message for an unknown name.
    /// </summary>
    internal static Weather? ResolveWeather(string name, BattleArea? area, out string? error)
    {
        switch (name.ToLowerInvariant())
        {
            case "clear": error = null; return Weather.Clear();
            case "overcast": error = null; return Weather.Overcast();
            case "storm": error = null; return Weather.Storm();
            case "clear-varying": error = null; return Weather.ClearVarying();
            case "overcast-varying": error = null; return Weather.OvercastVarying();
            case "storm-varying": error = null; return Weather.StormVarying();
            case "front": error = null; return Weather.FrontalPassage(area?.Width);
            case "shear": error = null; return Weather.Shear();
            default:
                error = $"unknown weather '{name}' (expected clear, overcast, storm, a *-varying variant, front, or shear)";
                return null;
        }
    }

    /// <summary>
    /// Resolve a <c>--map</c> argument to a file path. A bare name (no path separator,
    /// no <c>.json</c> extension) is resolved to <c>data/maps/&lt;name&gt;.json</c> by
    /// walking up from the app base directory (so <c>--map ridge</c> works); anything
    /// else is used as-is.
    /// </summary>
    internal static string ResolveMapPath(string arg)
    {
        var isBareName = !arg.Contains(Path.DirectorySeparatorChar)
                         && !arg.Contains(Path.AltDirectorySeparatorChar)
                         && !arg.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        if (!isBareName) return arg;

        // Search from the executable's directory and the working directory (walking up from
        // each) so a bare map name resolves in both a development build and a published /
        // single-file build (see LocateDataSubDir for why two roots are needed).
        var roots = new[]
        {
            new DirectoryInfo(AppContext.BaseDirectory),
            new DirectoryInfo(Directory.GetCurrentDirectory()),
        };
        foreach (var root in roots)
        {
            for (var dir = root; dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "data", "maps", arg + ".json");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return arg; // let MapLoader.Load report the missing file
    }

    /// <summary>
    /// The map loader the validation harness and the canonical-scenario builder thread to
    /// the engagements (I2): a bare map name (an engagement's <c>Map</c> field - e.g.
    /// "english-channel") resolves to <c>data/maps/&lt;name&gt;.json</c> via
    /// <see cref="ResolveMapPath"/> and loads with <see cref="MapLoader"/>. Core is
    /// location-agnostic - the engagement names its map, the caller resolves it (the same
    /// split the roster and missile catalog carry).
    /// </summary>
    private static BattleArea LoadMap(string name) => MapLoader.Load(ResolveMapPath(name));

    /// <summary>Build the skirmish scenario, loading the Fencer model from the data directory.</summary>
    private static Scenario? CreateSkirmishScenario(int seed, out string? error)
    {
        try
        {
            var fencer = AircraftModelLoader.Load(Path.Combine(LocateAircraftDataDir(), "fencer.json"));
            error = null;
            return Scenarios.Skirmish(fencer, seed);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            error = $"could not load the Fencer aircraft model: {ex.Message}";
            return null;
        }
    }

    /// <summary>Build the multi-type modern scenario, loading the aircraft roster.</summary>
    private static Scenario? CreateModernScenario(int seed, double scale, out string? error)
    {
        try
        {
            var roster = AircraftModelLoader.LoadDirectory(LocateAircraftDataDir());
            error = null;
            return Scenarios.ModernBattle(roster, seed, scale);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            error = $"could not load the aircraft data directory: {ex.Message}";
            return null;
        }
    }

    /// <summary>
    /// Build one of the T3.5 canonical engagements as a battle (the TacView eyeball path:
    /// <c>--scenario f16vmig29 --tacview out.acmi</c>). The name matches the engagement's
    /// stable identifier case-insensitively. The roster and missile catalog come from the
    /// repo's data directory, so the airframes fight with their real named weapons.
    /// </summary>
    private static Scenario? CreateCanonicalScenario(string name, int seed, out string? error)
    {
        var engagement = CanonicalEngagements.All.FirstOrDefault(
            e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (engagement is null)
        {
            error = $"unknown canonical scenario '{name}' " +
                    $"(expected {string.Join(", ", CanonicalEngagements.All.Select(e => e.Name.ToLowerInvariant()))})";
            return null;
        }

        try
        {
            var roster = AircraftModelLoader.LoadDirectory(LocateAircraftDataDir());
            MissileCatalog catalog;
            try
            {
                catalog = MissileTypeLoader.LoadDirectory(LocateMissilesDataDir());
            }
            catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
            {
                Console.Error.WriteLine($"warning: could not load the missile data directory ({ex.Message}); using built-in missiles");
                catalog = MissileCatalog.Default;
            }
            error = null;
            return engagement.CreateScenario(roster, catalog, seed, LoadMap);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or ArgumentException or InvalidDataException)
        {
            error = $"could not build the '{engagement.Name}' engagement: {ex.Message}";
            return null;
        }
    }

    /// <summary>Build the multi-type WWII scenario, loading the aircraft roster.</summary>
    private static Scenario? CreateWWIIScenario(int seed, double scale, out string? error)
    {
        try
        {
            var roster = AircraftModelLoader.LoadDirectory(LocateAircraftDataDir());
            error = null;
            return Scenarios.WWII(roster, seed, scale);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            error = $"could not load the aircraft data directory: {ex.Message}";
            return null;
        }
    }

    /// <summary>Build the multi-type cold-war scenario, loading the aircraft roster.</summary>
    private static Scenario? CreateColdWarScenario(int seed, double scale, out string? error)
    {
        try
        {
            var roster = AircraftModelLoader.LoadDirectory(LocateAircraftDataDir());
            error = null;
            return Scenarios.ColdWar(roster, seed, scale);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            error = $"could not load the aircraft data directory: {ex.Message}";
            return null;
        }
    }

    /// <summary>
    /// Locate the repo's <c>data/&lt;subDir&gt;</c> directory. Searches from two roots - the
    /// executable's directory and the current working directory - walking up the tree from
    /// each. The executable root covers a development build (the repo root is an ancestor
    /// of the build output) and a published build that ships <c>data/</c> beside the exe;
    /// the working-directory root covers a published / single-file build launched from a
    /// directory that contains <c>data/</c> (where there is no repo ancestor to walk up to).
    /// </summary>
    internal static string LocateDataSubDir(string subDir)
    {
        var roots = new[]
        {
            new DirectoryInfo(AppContext.BaseDirectory),
            new DirectoryInfo(Directory.GetCurrentDirectory()),
        };
        foreach (var root in roots)
        {
            for (var dir = root; dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "data", subDir);
                if (Directory.Exists(candidate)) return candidate;
            }
        }
        throw new DirectoryNotFoundException(
            $"data/{subDir} not found above {AppContext.BaseDirectory} or {Directory.GetCurrentDirectory()}");
    }

    /// <summary>Locate the repo's <c>data/aircraft</c> directory (see <see cref="LocateDataSubDir"/>).</summary>
    private static string LocateAircraftDataDir() => LocateDataSubDir("aircraft");

    /// <summary>Locate the repo's <c>data/missiles</c> directory (see <see cref="LocateDataSubDir"/>).</summary>
    private static string LocateMissilesDataDir() => LocateDataSubDir("missiles");

    /// <summary>
    /// Print the version line (<c>AirCombat.Terminal &lt;version&gt;</c>) and return 0
    /// (E4). The version comes from <see cref="BuildInfo"/> - the single repo-wide
    /// source (<c>Directory.Build.props</c>'s <c>&lt;Version&gt;</c>) - so the CLI can
    /// never drift from the build. Extracted so the <c>--version</c> path is
    /// unit-testable without launching the app.
    /// </summary>
    internal static int PrintVersion()
    {
        Console.WriteLine($"AirCombat.Terminal {BuildInfo.Version}");
        return 0;
    }

    /// <summary>Print a usage error to stderr and return a non-zero exit code.</summary>
    internal static int Fail(string message)
    {
        Console.Error.WriteLine($"error: {message}");
        Console.Error.WriteLine("usage: AirCombat.Terminal [--non-interactive] [--ticks <n>] [--seed <n>] [--tacview <file>] [--lockloss <file>] [--events <file>] [--endgame <file>] [--record <file>] [--replay <file>] [--map <file>] [--scenario <name>] [--scale <n>] [--launch-pct <0..1>] [--sensor-pct <0..1>] [--weather <name>] [--version]");
        return 1;
    }

    /// <summary>
    /// Read a console property, returning -1 if it throws (e.g. on redirected output, where
    /// <c>Console.WindowHeight</c> and friends throw). Used by the diagnostics log.
    /// </summary>
    internal static int SafeInt(Func<int> read)
    {
        try { return read(); }
        catch { return -1; }
    }

    /// <summary>
    /// Open a diagnostics log if the <c>AIRCOMBAT_DIAG</c> environment variable is set (its
    /// value is the output path; <c>1</c>/<c>true</c> default to <c>aircombat-diag.txt</c>).
    /// Returns null otherwise. This is a debugging aid for the full-screen redraw: it records
    /// the console geometry (window vs buffer size, cursor position) and the rendered frame
    /// height each frame, so a display misalignment can be diagnosed against the real numbers
    /// rather than guessed at. It only reads console state and writes to a file, so it never
    /// affects the simulation. Best-effort: any failure just disables the log.
    /// </summary>
    internal static StreamWriter? OpenDiagnostics()
    {
        var path = Environment.GetEnvironmentVariable("AIRCOMBAT_DIAG");
        if (string.IsNullOrEmpty(path)) return null;
        if (path is "1" or "true") path = "aircombat-diag.txt";
        try
        {
            var writer = new StreamWriter(path, append: false) { AutoFlush = true };
            writer.WriteLine($"=== AirCombat diagnostics {DateTime.Now:O} ===");
            writer.WriteLine($"redirected={Console.IsOutputRedirected}");
            writer.WriteLine($"window={SafeInt(() => Console.WindowWidth)}x{SafeInt(() => Console.WindowHeight)}");
            writer.WriteLine($"buffer={SafeInt(() => Console.BufferWidth)}x{SafeInt(() => Console.BufferHeight)}");
            return writer;
        }
        catch
        {
            return null;
        }
    }

    internal static int RunInteractive(BattleSimulation sim, TacViewExporter? exporter, string? tacviewFile,
        IScreen screen, IInput input)
    {
        var redirected = screen.IsOutputRedirected;
        var useColor = !redirected;
        // Fit the frame to the terminal. Width: capped at FrameWidth (so a wide window keeps
        // the usual 110-col look) but never wider than the window - a wider frame wraps every
        // line and misaligns the full-screen redraw. Height: the map gets whatever rows are
        // left after the chrome (which grows with the squadron count - 12 in the modern
        // scenario), and the event log shrinks if the window is too short; the rendered frame
        // is additionally capped to the window height (see FormatFrame) so it never scrolls.
        var windowWidth = redirected ? FrameWidth : screen.WindowWidth;
        var windowHeight = redirected ? 24 : screen.WindowHeight;
        var cols = Math.Min(FrameWidth, windowWidth);
        var (mapRows, eventLines) = FrameFitter.FitFrame(windowHeight, sim.Squadrons.Count);
        var renderer = new IsoRenderer(sim, cols: cols, mapRows: mapRows, maxEvents: eventLines, useColor: useColor);
        var commands = new CommandHandler();
        var speed = 1.0;
        var paused = false;
        var lastFrame = Environment.TickCount64;
        var tickAccumulator = 0.0; // fractional sim-seconds carried between frames

        // Optional diagnostics log (AIRCOMBAT_DIAG env var): records the real console geometry
        // and frame height each frame so a display misalignment can be diagnosed against the
        // numbers. Only active on a real terminal (the issue never occurs on redirected output).
        var diag = !redirected ? OpenDiagnostics() : null;
        if (diag != null)
            diag.WriteLine($"config: cols={cols} mapRows={mapRows} eventLines={eventLines} squadrons={sim.Squadrons.Count}");

        // Enter the alternate screen buffer: a clean, window-sized screen with no scrollback,
        // so SetCursorPosition(0,0) is always the visible top of the screen. Console.Clear()
        // alone does NOT remove pre-existing scrollback - per the .NET docs it only resizes
        // the buffer to the window if the window size changed since app start - so with a
        // buffer taller than the visible window (shell history, a previous run) the (0,0)
        // redraw landed above the visible area and the frame drifted: the "rows update near
        // the top, mid sim" symptom. The alternate screen is the standard TUI mechanism
        // (vim/htop use it) and is restored on exit so the shell is intact. Gated on
        // !redirected: on piped output we skip the full-screen redraw entirely and don't
        // want escape sequences written to the file.
        if (!redirected)
        {
            screen.EnterAltScreen(); // switch to the alternate screen buffer
            screen.Clear();
            // Ctrl+C terminates the process without running the finally below, which would
            // leave the user on a blank alternate screen. Restore the primary screen first,
            // then exit (130 = the conventional SIGINT exit code).
            screen.SetCancelHandler(() =>
            {
                screen.LeaveAltScreen();
                screen.Flush();
                diag?.Dispose();
                Environment.Exit(130);
            });
        }
        if (diag != null)
            diag.WriteLine($"after alt+clear: cursor={SafeInt(() => Console.CursorLeft)},{SafeInt(() => Console.CursorTop)} buffer={SafeInt(() => Console.BufferWidth)}x{SafeInt(() => Console.BufferHeight)}");

        try
        {
            while (!sim.BattleOver && !commands.Quit)
            {
                commands.Process(sim, input);
                if (commands.PauseToggled) { paused = !paused; commands.PauseToggled = false; }
                if (commands.SpeedChange != 0)
                {
                    // Apply the accumulated change (a held key queues several steps), capped so
                    // a long-held key can't jump the speed by orders of magnitude in one frame.
                    var steps = Math.Clamp(Math.Abs(commands.SpeedChange), 1, 5);
                    var factor = commands.SpeedChange > 0 ? 2 : 0.5;
                    for (var i = 0; i < steps; i++)
                        speed = Math.Clamp(speed * factor, 0.1, 100);
                    commands.SpeedChange = 0;
                }

                if (!paused)
                {
                    var now = Environment.TickCount64;
                    // TickCount64 can go backwards (a system clock adjustment, a suspend/resume),
                    // which would make elapsed negative and briefly "rewind" the sim. Clamp it
                    // to zero so a backwards tick is treated as a no-op frame, not a rewind.
                    var elapsed = Math.Max(0.0, (now - lastFrame) / 1000.0);
                    // Fractional tick accumulator: a 50 ms frame at 1x speed is only half a
                    // tick, so the remainder carries over to the next frame instead of being
                    // truncated (truncation made 1x speed run at roughly half rate). The
                    // backlog is capped to avoid a spiral of death at high speeds.
                    tickAccumulator += elapsed * speed;
                    tickAccumulator = Math.Min(tickAccumulator, 2000 * Tick);
                    var ticks = (int)(tickAccumulator / Tick);
                    tickAccumulator -= ticks * Tick;
                    for (var i = 0; i < ticks && !sim.BattleOver; i++)
                    {
                        sim.Tick(Tick);
                        exporter?.Update();
                    }
                }
                lastFrame = Environment.TickCount64;

                // Only do the full-screen redraw when writing to a real terminal; on
                // redirected output (e.g. piped to a file) SetCursorPosition throws.
                if (!redirected)
                {
                    // Re-fit if the window was resized: a frame that no longer fits wraps
                    // (wider) or scrolls (taller), misaligning the full-screen redraw. Only
                    // re-fit when the computed frame config actually changes, so a resize that
                    // leaves the config unchanged doesn't flicker.
                    var winW = screen.WindowWidth;
                    var winH = screen.WindowHeight;
                    var newCols = Math.Min(FrameWidth, winW);
                    var (newMapRows, newEventLines) = FrameFitter.FitFrame(winH, sim.Squadrons.Count);
                    if (newCols != cols || newMapRows != mapRows || newEventLines != eventLines)
                    {
                        cols = newCols;
                        mapRows = newMapRows;
                        eventLines = newEventLines;
                        renderer = new IsoRenderer(sim, cols: cols, mapRows: mapRows, maxEvents: eventLines, useColor: useColor);
                        screen.Clear();
                    }
                    renderer.SetView(commands.Zoom, commands.PanX, commands.PanY, commands.PanZ);
                    screen.SetCursorPosition(0, 0);
                    var frame = FrameFitter.FormatFrame(renderer.RenderFrame(commands.SelectedSquadron, speed, paused, commands.EventScroll), cols, winH);
                    screen.Write(frame);
                    if (diag != null)
                    {
                        var t = (int)sim.Time;
                        // frameH = rendered line count. The frame has no trailing newline, so
                        // the split is exactly the line count (the -1 guard is a no-op now but
                        // keeps the count correct if a trailing newline ever returns).
                        // cur = cursor after the write.
                        diag.WriteLine($"t={Inv(t / 3600, "00")}:{Inv(t / 60 % 60, "00")}:{Inv(t % 60, "00")} frameH={frame.Split('\n').Length - (frame.EndsWith('\n') ? 1 : 0)} " +
                                       $"win={SafeInt(() => Console.WindowWidth)}x{SafeInt(() => Console.WindowHeight)} " +
                                       $"buf={SafeInt(() => Console.BufferWidth)}x{SafeInt(() => Console.BufferHeight)} " +
                                       $"cur={SafeInt(() => Console.CursorLeft)},{SafeInt(() => Console.CursorTop)} events={sim.Events.Count}");
                    }
                }
                Thread.Sleep(50); // ~20 fps render
            }
        }
        finally
        {
            // Restore the primary screen (the shell) even on an unexpected exception, so the
            // user isn't left on a blank alternate screen. The summary then prints to the
            // restored shell.
            if (!redirected)
                screen.LeaveAltScreen();
            diag?.Dispose();
        }

        PrintSummary(sim, tacviewFile);
        return 0;
    }

    internal static void PrintSummary(BattleSimulation sim, string? tacviewFile = null)
    {
        var t = (int)sim.Time;
        Console.WriteLine();
        Console.WriteLine($"=== {sim.Area.Name} — {sim.Result ?? "in progress"} ===");
        Console.WriteLine($"Time: {Inv(t / 3600, "00")}:{Inv(t / 60 % 60, "00")}:{Inv(t % 60, "00")}");
        if (tacviewFile != null)
            Console.WriteLine($"TacView: {tacviewFile} (open in TacView to replay)");
        foreach (var faction in new[] { Faction.Blue, Faction.Red })
        {
            var alive = sim.Aircraft.Where(a => a.Alive && a.Faction == faction).ToList();
            Console.WriteLine($"{faction}: {alive.Count} surviving");
            foreach (var a in alive)
            {
                var hdg = a.Heading * 180 / Math.PI;
                // A landed jet is retired (still Alive, but on the ground): show "Landed"
                // rather than the pilot's Dead state, which would read as a loss.
                var state = a.Landed ? "Landed" : sim.GetPilot(a.Id)?.State.ToString() ?? "none";
                Console.WriteLine($"  {a.Callsign,-12} pos ({Inv(a.Pos.X, "F0"),6},{Inv(a.Pos.Y, "F0"),6}) hdg {Inv(hdg, "F0"),6}°  {state,-8} contacts {a.Contacts.Count}");
            }
        }
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        // I1 (subsystem damage): an ejected pilot's jet is lost too (the battle-end check
        // reads it out of FlyingCount) - it gets its own counter, because it is a mission
        // kill (the pilot bailed out), not a shoot-down.
        var ejected = sim.Events.Count(e => e.Type == SimEventType.Ejected);
        var landed = sim.Events.Count(e => e.Type == SimEventType.Landed);
        Console.WriteLine($"Kills: {kills}  Crashes: {crashes}  Ejected: {ejected}  Landed: {landed}");

        // The end-of-battle weapon summary, over the shot records: the per-weapon
        // performance table, the per-shot missile log (launcher, target, launch range,
        // closest approach, outcome), the gun aggregate, and the kill tally by launcher.
        // A pure observer (the Shot contract); no-op in a battle that fired nothing.
        BattleSummary.Print(sim);

        // F1: the launch-gate telemetry (observer-only): which gates refused the battle's
        // missile-launch attempts, and how often. Sorted by count (deterministic - the
        // dictionary's enumeration order never leaks into the output). Empty in a battle
        // where every attempt launched.
        if (sim.LaunchGate.Total > 0)
        {
            Console.WriteLine("Launch gate rejections:");
            foreach (var (reason, n) in sim.LaunchGate.Counts
                         .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key))
                Console.WriteLine($"  {reason,-16} {n,7}");
        }

        PrintEntityModel(sim);
    }

    /// <summary>
    /// Demonstrate the unified dynamic-object (entity) model: the population by kind,
    /// and a full attribute dump (geographic coordinates, attitude, performance/status
    /// metrics) for a sample of each kind.
    /// </summary>
    private static void PrintEntityModel(BattleSimulation sim)
    {
        var geo = sim.Area.Geo;
        var entities = sim.AllEntities.ToList();

        Console.WriteLine();
        Console.WriteLine($"Dynamic objects: {entities.Count} total");
        foreach (var group in entities.GroupBy(e => e.Kind).OrderBy(g => g.Key.ToString()))
            Console.WriteLine($"  {group.Key,-14} {group.Count()}");

        Console.WriteLine();
        Console.WriteLine("Sample entity attributes (id, name, WGS84, attitude, metrics):");
        var samples = new (EntityKind Kind, IEntity? Entity)[]
        {
            (EntityKind.Aircraft, sim.Aircraft.FirstOrDefault(a => a.Alive)),
            (EntityKind.Missile, sim.Missiles.FirstOrDefault(m => m.State != MissileState.Dead)),
            (EntityKind.Ship, sim.Ships.FirstOrDefault(s => s.Alive)),
            (EntityKind.GroundVehicle, sim.GroundUnits.FirstOrDefault(g => g.Alive && g.MaxSpeed > 0)),
            (EntityKind.Bullet, sim.Bullets.FirstOrDefault(b => b.Alive)),
        };
        foreach (var (kind, e) in samples)
        {
            if (e == null)
            {
                Console.WriteLine($"  {kind,-14} (none live)");
                continue;
            }
            var (lat, lon, alt) = e.ToGeo(geo);
            Console.WriteLine(
                $"  {kind,-14} #{e.Id,-5} {e.Name,-16} " +
                $"lat {Inv(lat, "F5"),9}  lon {Inv(lon, "F5"),9}  alt {Inv(DisplayUnits.Feet(alt), "F0"),7} ft | " +
                $"roll {Inv(e.Roll * 180 / Math.PI, "F1"),5}°  pitch {Inv(e.Pitch * 180 / Math.PI, "F1"),5}°  hdg {Inv(e.Heading * 180 / Math.PI, "F0"),5}° | " +
                $"spd {Inv(DisplayUnits.Knots(e.Airspeed), "F0"),6} kt  {Inv(e.LoadFactor, "F1"),4}g  AoA {Inv(e.AngleOfAttack * 180 / Math.PI, "F1"),4}°  " +
                $"fuel {Inv(e.Fuel, "F0"),8}  radar {e.RadarState,-6}  hp {Inv(e.Integrity, "F2")}");
        }
    }
}

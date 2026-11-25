using System.Globalization;
using System.IO;
using System.Text;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.TacView;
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
        // setting the encoding throws — in that case keep the console's default encoding.
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* keep the console default */ }

        var (options, parseError) = Cli.Parse(args);
        if (options is null) return Fail(parseError ?? "invalid arguments");

        var sim = CreateSim(options.ScenarioName, options.Seed, options.MapPath, options.Scale, options.LaunchPct, options.SensorPct, out var scenarioError);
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
            PrintSummary(sim, options.TacviewFile);
            return 0;
        }

        var code = RunInteractive(sim, exporter, options.TacviewFile);
        exporter?.Close();
        return code;
    }

    /// <summary>
    /// Creates a TacView exporter for the given file path, or null if no path was given.
    /// The exporter owns (and will dispose) its writer.
    /// </summary>
    private static TacViewExporter? CreateExporter(BattleSimulation sim, string? file)
    {
        if (file == null) return null;
        var writer = new StreamWriter(file, append: false, Encoding.UTF8);
        return new TacViewExporter(sim, writer, ownsWriter: true);
    }

    /// <summary>
    /// Format a number with the invariant culture (a "." decimal separator) so the CSV
    /// analysis files are parseable regardless of the host's locale — a comma-decimal
    /// culture (de, fr, …) would otherwise write "1234,5", which a CSV reader splits into
    /// two fields and corrupts the file.
    /// </summary>
    private static string Inv(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes the battle's midcourse datalink lock losses (the cause factors for each
    /// pitbull transition) to a CSV file, for analysis. No-op if no path was given. The
    /// columns are the <see cref="AirCombat.Core.LockLoss"/> fields; booleans are written
    /// as 1/0. Numbers use the invariant culture (see <see cref="Inv"/>).
    /// </summary>
    private static void WriteLockLosses(BattleSimulation sim, string? file)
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
    private static void WriteEvents(BattleSimulation sim, string? file)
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
    /// Build the simulation for the requested scenario. <c>skirmish</c> is the built-in
    /// two-squadron dogfight (the Fencer, loaded from <c>data/aircraft</c>); <c>modern</c>
    /// loads the data-driven roster from <c>data/aircraft</c> and fields twelve of them in
    /// a multi-type battle. An optional <c>mapPath</c> (a <c>--map</c> file) overrides the
    /// scenario's map — e.g. a heightmap from <c>data/maps</c> — so the battle runs over
    /// real terrain.
    /// </summary>
    private static BattleSimulation CreateSim(string scenarioName, int seed, string? mapPath, double scale, double launchPct, double? sensorPct, out string? error)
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
            default:
                scenario = null;
                error = $"unknown scenario '{scenarioName}' (expected 'skirmish' or 'modern')";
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

        // Optional map override: load a map file and use it as the battle area. The
        // scenario's unit placements are unchanged, so the map should match the
        // scenario's expected size (a 40×40 modern map for the built-in scenarios).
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

        error = null;
        return scenario.Build();
    }

    /// <summary>
    /// Resolve a <c>--map</c> argument to a file path. A bare name (no path separator,
    /// no <c>.json</c> extension) is resolved to <c>data/maps/&lt;name&gt;.json</c> by
    /// walking up from the app base directory (so <c>--map ridge</c> works); anything
    /// else is used as-is.
    /// </summary>
    private static string ResolveMapPath(string arg)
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
    /// Locate the repo's <c>data/&lt;subDir&gt;</c> directory. Searches from two roots — the
    /// executable's directory and the current working directory — walking up the tree from
    /// each. The executable root covers a development build (the repo root is an ancestor
    /// of the build output) and a published build that ships <c>data/</c> beside the exe;
    /// the working-directory root covers a published / single-file build launched from a
    /// directory that contains <c>data/</c> (where there is no repo ancestor to walk up to).
    /// </summary>
    private static string LocateDataSubDir(string subDir)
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

    /// <summary>Print a usage error to stderr and return a non-zero exit code.</summary>
    private static int Fail(string message)
    {
        Console.Error.WriteLine($"error: {message}");
        Console.Error.WriteLine("usage: AirCombat.Terminal [--non-interactive] [--ticks <n>] [--seed <n>] [--tacview <file>] [--lockloss <file>] [--events <file>] [--map <file>] [--scenario <name>] [--scale <n>] [--launch-pct <0..1>] [--sensor-pct <0..1>]");
        return 1;
    }

    /// <summary>
    /// The console window height, or a sensible default if it can't be read (e.g. output
    /// is redirected, where <c>Console.WindowHeight</c> throws).
    /// </summary>
    private static int SafeWindowHeight()
    {
        try { return Console.WindowHeight; }
        catch { return 24; }
    }

    /// <summary>
    /// The console window width, or a sensible default if it can't be read (e.g. output is
    /// redirected, where <c>Console.WindowWidth</c> throws).
    /// </summary>
    private static int SafeWindowWidth()
    {
        try { return Console.WindowWidth; }
        catch { return FrameWidth; }
    }

    /// <summary>
    /// Read a console property, returning -1 if it throws (e.g. on redirected output, where
    /// <c>Console.WindowHeight</c> and friends throw). Used by the diagnostics log.
    /// </summary>
    private static int SafeInt(Func<int> read)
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
    private static StreamWriter? OpenDiagnostics()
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

    /// <summary>
    /// Size the frame to the console window. The frame is: header + map + "Squadrons:" +
    /// one line per squadron + "Events:" + event lines + controls. The map gets whatever
    /// rows are left after the chrome (which grows with the squadron count) and a 2-line
    /// margin; the event log shrinks if the window is too short for the map's floor. This
    /// must keep the frame within the window — a taller frame scrolls the console every
    /// frame and misaligns the full-screen redraw (this is what broke the 12-squadron
    /// modern scenario, whose chrome is 21 lines, not the ~15 the old constant assumed).
    /// </summary>
    internal static (int mapRows, int eventLines) FitFrame(int windowHeight, int squadronCount)
    {
        const int fixedChrome = 4; // header, "Squadrons:", "Events:", controls
        const int maxEvents = 5;
        const int minMapRows = 4;
        const int margin = 2;

        var budget = windowHeight - fixedChrome - squadronCount - margin; // rows for map + events
        var mapRows = Math.Max(minMapRows, budget - maxEvents);
        var eventLines = Math.Clamp(budget - mapRows, 1, maxEvents);
        return (mapRows, eventLines);
    }

    private static int RunInteractive(BattleSimulation sim, TacViewExporter? exporter, string? tacviewFile)
    {
        var redirected = Console.IsOutputRedirected;
        var useColor = !redirected;
        // Fit the frame to the terminal. Width: capped at FrameWidth (so a wide window keeps
        // the usual 110-col look) but never wider than the window — a wider frame wraps every
        // line and misaligns the full-screen redraw. Height: the map gets whatever rows are
        // left after the chrome (which grows with the squadron count — 12 in the modern
        // scenario), and the event log shrinks if the window is too short; the rendered frame
        // is additionally capped to the window height (see FormatFrame) so it never scrolls.
        var windowWidth = redirected ? FrameWidth : SafeWindowWidth();
        var windowHeight = redirected ? 24 : SafeWindowHeight();
        var cols = Math.Min(FrameWidth, windowWidth);
        var (mapRows, eventLines) = FitFrame(windowHeight, sim.Squadrons.Count);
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
        // alone does NOT remove pre-existing scrollback — per the .NET docs it only resizes
        // the buffer to the window if the window size changed since app start — so with a
        // buffer taller than the visible window (shell history, a previous run) the (0,0)
        // redraw landed above the visible area and the frame drifted: the "rows update near
        // the top, mid sim" symptom. The alternate screen is the standard TUI mechanism
        // (vim/htop use it) and is restored on exit so the shell is intact. Gated on
        // !redirected: on piped output we skip the full-screen redraw entirely and don't
        // want escape sequences written to the file.
        if (!redirected)
        {
            Console.Write("\x1b[?1049h"); // switch to the alternate screen buffer
            Console.Clear();
            // Ctrl+C terminates the process without running the finally below, which would
            // leave the user on a blank alternate screen. Restore the primary screen first,
            // then exit (130 = the conventional SIGINT exit code).
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                Console.Write("\x1b[?1049l");
                Console.Out.Flush();
                diag?.Dispose();
                Environment.Exit(130);
            };
        }
        if (diag != null)
            diag.WriteLine($"after alt+clear: cursor={SafeInt(() => Console.CursorLeft)},{SafeInt(() => Console.CursorTop)} buffer={SafeInt(() => Console.BufferWidth)}x{SafeInt(() => Console.BufferHeight)}");

        try
        {
            while (!sim.BattleOver && !commands.Quit)
            {
                commands.Process(sim);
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
                    // Fractional tick accumulator: a 50 ms frame at 1× speed is only half a
                    // tick, so the remainder carries over to the next frame instead of being
                    // truncated (truncation made 1× speed run at roughly half rate). The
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
                    var winW = SafeWindowWidth();
                    var winH = SafeWindowHeight();
                    var newCols = Math.Min(FrameWidth, winW);
                    var (newMapRows, newEventLines) = FitFrame(winH, sim.Squadrons.Count);
                    if (newCols != cols || newMapRows != mapRows || newEventLines != eventLines)
                    {
                        cols = newCols;
                        mapRows = newMapRows;
                        eventLines = newEventLines;
                        renderer = new IsoRenderer(sim, cols: cols, mapRows: mapRows, maxEvents: eventLines, useColor: useColor);
                        Console.Clear();
                    }
                    renderer.SetView(commands.Zoom, commands.PanX, commands.PanY);
                    Console.SetCursorPosition(0, 0);
                    var frame = FormatFrame(renderer.RenderFrame(commands.SelectedSquadron, speed, paused, commands.EventScroll), cols, winH);
                    Console.Write(frame);
                    if (diag != null)
                    {
                        var t = (int)sim.Time;
                        // frameH = rendered line count. The frame has no trailing newline, so
                        // the split is exactly the line count (the -1 guard is a no-op now but
                        // keeps the count correct if a trailing newline ever returns).
                        // cur = cursor after the write.
                        diag.WriteLine($"t={t / 3600:00}:{t / 60 % 60:00}:{t % 60:00} frameH={frame.Split('\n').Length - (frame.EndsWith('\n') ? 1 : 0)} " +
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
                Console.Write("\x1b[?1049l");
            diag?.Dispose();
        }

        PrintSummary(sim, tacviewFile);
        return 0;
    }

    /// <summary>
    /// Pad/truncate each line to the frame width and cap the line count to the frame height,
    /// so a full redraw overwrites every cell of the window and no line wraps. Width is
    /// measured in *visible* columns (ANSI escape sequences occupy no cells — see
    /// <see cref="FitLine"/>), so a colored map row is never clipped at its right edge. The
    /// result has NO trailing newline: the cursor ends on the last row without a newline, so
    /// the terminal never scrolls. (A trailing newline that lands the cursor on the window's
    /// bottom row makes Windows Terminal nudge its viewport down one row per frame — the
    /// accumulating drift that ghosted the squadron block. Writing the last row's cells, with
    /// no newline after it, does not scroll.) Exposed (internal) so the width/height
    /// invariants are unit-testable.
    /// </summary>
    internal static string FormatFrame(string frame, int width, int height)
    {
        var raw = frame.Split('\n');
        // RenderFrame ends with a trailing newline, which Split turns into a final empty
        // element; drop it so the frame is exactly its content rows (not content + 1).
        if (frame.EndsWith('\n'))
            raw = raw[..^1];

        var count = Math.Min(raw.Length, height);
        var sb = new System.Text.StringBuilder(count * (width + 1));
        for (var i = 0; i < count; i++)
        {
            sb.Append(FitLine(raw[i].TrimEnd('\r'), width));
            if (i < count - 1)
                sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Fit a single line to exactly <paramref name="width"/> *visible* columns, accounting
    /// for ANSI escape sequences (which occupy no visible cells). A line shorter than the
    /// width is padded with spaces; a longer line is truncated at a visible-character
    /// boundary. The line is always left in the default color (a reset is appended if it
    /// ended in a non-default SGR state), so the padding and the next line start clean.
    /// </summary>
    /// <remarks>
    /// This is what makes the full-screen redraw overwrite every cell: without it,
    /// <see cref="FormatFrame"/> would measure the line's *string* length (which counts every
    /// escape byte) and clip the rightmost *visible* cells — ghosting the map's right edge,
    /// since a colored map row is `cols + (escape count)` string chars long.
    /// </remarks>
    internal static string FitLine(string line, int width)
    {
        var sb = new System.Text.StringBuilder(width + 8);
        var visible = 0;
        var nonDefault = false; // whether the current SGR state needs a reset at line end
        var i = 0;
        while (i < line.Length && visible < width)
        {
            var c = line[i];
            if (c == '\x1b' && i + 1 < line.Length && line[i + 1] == '[')
            {
                // Copy the whole CSI sequence (ESC '[' + params + final byte 0x40-0x7E).
                var j = i + 2;
                while (j < line.Length && line[j] < 0x40) j++; // params are 0x30-0x3F
                if (j < line.Length)
                {
                    sb.Append(line, i, j - i + 1); // include the final byte
                    if (line[j] == 'm')
                        nonDefault = !IsDefaultSgr(line, i + 2, j);
                    i = j + 1;
                }
                else
                {
                    // A truncated/malformed escape at the end of the line: copy the rest.
                    sb.Append(line, i, line.Length - i);
                    i = line.Length;
                }
            }
            else
            {
                sb.Append(c);
                visible++;
                i++;
            }
        }
        if (nonDefault)
            sb.Append("\x1b[0m"); // end the line in the default color
        if (visible < width)
            sb.Append(' ', width - visible); // pad short lines out to the frame width
        return sb.ToString();
    }

    /// <summary>
    /// Whether an SGR (Select Graphic Rendition) param list denotes the default state. The
    /// list is the text between <c>\x1b[</c> and the final <c>m</c> (e.g. "0", "34", "1;34").
    /// It is default only when every value is 0 (or the list is empty, which is a reset).
    /// </summary>
    private static bool IsDefaultSgr(string s, int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            var c = s[k];
            if (c >= '1' && c <= '9')
                return false; // any non-zero digit → a non-default attribute is set
        }
        return true;
    }

    private static void PrintSummary(BattleSimulation sim, string? tacviewFile = null)
    {
        var t = (int)sim.Time;
        Console.WriteLine();
        Console.WriteLine($"=== {sim.Area.Name} — {sim.Result ?? "in progress"} ===");
        Console.WriteLine($"Time: {t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}");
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
                Console.WriteLine($"  {a.Callsign,-12} pos ({a.Pos.X,6:F0},{a.Pos.Y,6:F0}) hdg {hdg,6:F0}°  {state,-8} contacts {a.Contacts.Count}");
            }
        }
        var kills = sim.Events.Count(e => e.Type == SimEventType.Kill);
        var crashes = sim.Events.Count(e => e.Type == SimEventType.Crash);
        var landed = sim.Events.Count(e => e.Type == SimEventType.Landed);
        Console.WriteLine($"Kills: {kills}  Crashes: {crashes}  Landed: {landed}");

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
                $"lat {lat,9:F5}  lon {lon,9:F5}  alt {alt,7:F0} m | " +
                $"roll {e.Roll * 180 / Math.PI,5:F1}°  pitch {e.Pitch * 180 / Math.PI,5:F1}°  hdg {e.Heading * 180 / Math.PI,5:F0}° | " +
                $"spd {e.Airspeed,6:F0}  {e.LoadFactor,4:F1}g  AoA {e.AngleOfAttack * 180 / Math.PI,4:F1}°  " +
                $"fuel {e.Fuel,8:F0}  radar {e.RadarState,-6}  hp {e.Integrity:F2}");
        }
    }
}

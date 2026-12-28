using System.Globalization;
using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.ManeuverDemo;

var (opts, error) = Cli.Parse(args);
if (error is not null)
{
    Console.Error.WriteLine(error);
    return error == Cli.Help ? 0 : 1; // --help is not an error
}
if (opts is null)
    return 1;

// --- The airframe fixture --------------------------------------------------------------
// A real roster airframe (the default F-16), loaded from data/aircraft like every other
// front-end: the demo flies the model the sim flies, not a test fixture.
string dataDir;
try
{
    dataDir = LocateDataSubDir("aircraft");
}
catch (DirectoryNotFoundException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

var modelPath = Path.Combine(dataDir, opts.Airframe + ".json");
if (!File.Exists(modelPath))
{
    Console.Error.WriteLine($"airframe '{opts.Airframe}' not found: {modelPath}");
    Console.Error.WriteLine($"available: {string.Join(", ", Directory.EnumerateFiles(dataDir, "*.json").Select(Path.GetFileNameWithoutExtension).Order())}");
    return 1;
}

var model = AircraftModelLoader.Load(modelPath);
var aircraft = new Aircraft(1)
{
    Callsign = "Demo",
    Faction = Faction.Blue,
    Model = model,
    Loadout = new Loadout(),
    Pos = new Vec3(0, 0, DemoDefaults.EntryAltitude),
    Heading = 0,
    Fuel = model.FuelCapacity,
    Integrity = 1.0,
    EngineOn = true,
};

// The element's wingman: the second ship of the two-ship element tactics. It joins at each
// element segment's entry (ResetWingForEntry places it in formation off the leader's
// carried pose) and flies the leader's complementary side against the same reference; the
// solo segments and the gaps are the leader's alone (the wingman is removed from the ACMI
// at each element segment's exit, like the segment's reference bandit).
var wingman = new Aircraft(2)
{
    Callsign = "Wing",
    Faction = Faction.Blue,
    Model = model,
    Loadout = new Loadout(),
    Pos = new Vec3(0, 0, DemoDefaults.EntryAltitude),
    Heading = 0,
    Fuel = model.FuelCapacity,
    Integrity = 1.0,
    EngineOn = true,
};
var weather = Weather.Clear();

// --- Fly the gallery --------------------------------------------------------------------
// One continuous flight: position + heading carry across segments (the ACMI ground track
// has no teleports); each segment resets the entry speed/attitude and places its own
// reference bandit. Between segments the jet flies a straight-and-level gap (the pilot's
// neutral, speed held) so the ground track shows clean separation. No RNG anywhere - the
// whole gallery is a pure function of the airframe model + the catalog, so the report and
// the ACMI are byte-reproducible.
//
// The element tactics fly as two ships: the leader (id 1) and the wingman (id 2) join in
// formation at the segment's entry, each flying its own side's law against the same
// reference until both have exited; the solo segments are the leader's alone.
var kinds = ManeuverCatalog.Order;
var results = new List<ManeuverResult>(kinds.Count);
var placements = new List<(Vec3 RefPos, Vec3 RefVel)>(kinds.Count);
var time = 0.0;

using AcmiWriter? acmi = opts.NoAcmi ? null : new AcmiWriter(
    opts.AcmiPath, DemoDefaults.OriginLat, DemoDefaults.OriginLon,
    $"AirCombat maneuver gallery - {model.Name}");

for (var i = 0; i < kinds.Count; i++)
{
    var kind = kinds[i];
    var spec = ManeuverCatalog.Entry(kind);
    var (refPos, refVel) = ManeuverFlight.ResetForEntry(aircraft, kind, spec, model);
    var wingSpec = ManeuverCatalog.Wingman(kind);

    ManeuverResult result;
    if (wingSpec is not null)
    {
        ManeuverFlight.ResetWingForEntry(wingman, aircraft, spec, model, wingSpec.Value);
        result = ManeuverFlight.RunElement(aircraft, wingman, kind, spec, model, weather, refPos, refVel);
    }
    else
    {
        result = ManeuverFlight.Run(aircraft, kind, spec, model, weather, refPos, refVel);
    }

    results.Add(result);
    placements.Add((refPos, refVel));
    time += result.SegmentSeconds;
    acmi?.WriteSegment(result, time - result.SegmentSeconds, refPos, refVel,
        i + 1, kinds.Count, model.Name);

    // The inter-maneuver spacing: straight-and-level between segments (no gap after the
    // last - there is no next to separate it from). The gap flies the pilot's neutral at the
    // live speed; position/heading carry into the next segment's ResetForEntry, so the track
    // stays continuous. The exit event above is the segment's completion marker; the gap
    // frames follow it, then the next segment's entry event opens the new one.
    if (i < kinds.Count - 1)
    {
        var gap = ManeuverFlight.Cruise(aircraft, weather, DemoDefaults.GapSeconds);
        acmi?.WriteCruise(gap, time, model.Name);
        time += gap.Count * ManeuverFlight.Dt;
    }
}

// --- The console gallery ----------------------------------------------------------------
GalleryReport.PrintHeader(model, opts, results.Count);
for (var i = 0; i < results.Count; i++)
    GalleryReport.PrintManeuver(results[i], i + 1, results.Count);
GalleryReport.PrintSummary(results, time, opts);

return 0;

// --- Helpers ----------------------------------------------------------------------------

// Walk up from the app base and the working directory for data/<subDir> (the terminal's
// resolution rule, so the tool works from a dev build and a published one).
static string LocateDataSubDir(string subDir)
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
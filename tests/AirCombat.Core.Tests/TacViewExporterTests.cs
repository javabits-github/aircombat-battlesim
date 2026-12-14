using System.Globalization;
using System.IO;
using AirCombat.Core.Air;
using AirCombat.Core.TacView;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests the TacView (ACMI) exporter: that a short battle produces a well-formed file that
/// parses back - a valid header, one frame per tick, and object records whose coordinates
/// and attitude are sane (correct origin, degrees, six-component T).
/// </summary>
public class TacViewExporterTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>Run a battle for <paramref name="ticks"/> ticks, exporting to a string.</summary>
    private static (BattleSimulation Sim, string Output) Run(Scenario scenario, int ticks)
    {
        var sim = scenario.Build();
        var writer = new StringWriter();
        var exporter = new TacViewExporter(sim, writer);
        for (var i = 0; i < ticks && !sim.BattleOver; i++)
        {
            sim.Tick(Tick);
            exporter.Update();
        }
        exporter.Close();
        return (sim, writer.ToString());
    }

    private static string[] Lines(string output) =>
        output.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

    [Fact]
    public void Header_Is_Valid_Acml()
    {
        var (_, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 42), 10);
        var lines = Lines(output);

        Assert.Equal("FileType=text/acmi/tacview", lines[0]);
        Assert.Equal("FileVersion=2.2", lines[1]);
        Assert.Contains(lines, l => l.StartsWith("0,ReferenceTime="));
        Assert.Contains(lines, l => l.StartsWith("0,Theater="));
        Assert.Contains(lines, l => l.StartsWith("0,DataSource="));
    }

    [Fact]
    public void One_Frame_Marker_Per_Tick()
    {
        const int ticks = 100;
        var (sim, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 42), ticks);

        var frames = Lines(output).Count(l => l.StartsWith('#'));
        // One frame marker per tick that actually ran, plus the final frame Close() writes.
        // Count the ticks that ran (from the sim clock) rather than assuming all of
        // `ticks` did: a more decisive retune could end the battle early, which would
        // otherwise break an exact `ticks + 1` pin.
        var ticksRan = (int)Math.Round(sim.Time / Tick);
        Assert.Equal(ticksRan + 1, frames);
    }

    [Fact]
    public void Aircraft_Records_Carry_Valid_Geo_And_Attitude()
    {
        // The Skirmish is a modern map anchored at (12°N, 115°E) - the South China Sea.
        const double originLat = 12.0, originLon = 115.0;

        var (sim, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 42), 200);
        var aircraftLines = Lines(output).Where(l => l.Contains("Type=Air+FixedWing")).ToArray();
        Assert.NotEmpty(aircraftLines);

        // id -> its T samples in file order (= time order). The exporter writes each live
        // object once per frame, so an object's lines are chronological.
        var byId = new Dictionary<string, List<string>>();

        foreach (var line in aircraftLines)
        {
            // <id>,T=lon|lat|alt|roll|pitch|yaw,Type=...
            var fields = line.Split(',');
            var t = fields[1];
            Assert.StartsWith("T=", t);
            var parts = t[2..].Split('|');
            Assert.Equal(6, parts.Length);

            var lon = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var lat = double.Parse(parts[1], CultureInfo.InvariantCulture);
            var alt = double.Parse(parts[2], CultureInfo.InvariantCulture);
            var roll = double.Parse(parts[3], CultureInfo.InvariantCulture);
            var pitch = double.Parse(parts[4], CultureInfo.InvariantCulture);
            var yaw = double.Parse(parts[5], CultureInfo.InvariantCulture);

            // All finite, and within a generous bound of the map origin (a broken geo
            // transform - e.g. the old (0,0) default - would land far outside this).
            Assert.All(new[] { lon, lat, alt, roll, pitch, yaw }, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
            Assert.InRange(lat, originLat - 0.5, originLat + 0.5);
            Assert.InRange(lon, originLon - 0.5, originLon + 0.5);

            // Angles are in degrees (the sim's radians converted). Pitch is derived from
            // the flight-path angle and can't accumulate, so it stays in (-90, 90). Roll
            // and yaw are unwrapped (continuous), so they may grow past +/-180° as an
            // object turns; cap them generously to catch gross errors without forbidding
            // accumulation.
            Assert.InRange(pitch, -90, 90);
            Assert.InRange(roll, -3600, 3600);
            Assert.InRange(yaw, -3600, 3600);

            if (!byId.TryGetValue(fields[0], out var list))
                byId[fields[0]] = list = new List<string>();
            list.Add(t[2..]);
        }

        // Every deployed aircraft appears at least once.
        Assert.Equal(sim.Aircraft.Count, byId.Count);

        // The exported attitude must be continuous: the exporter unwraps the sim's wrapped
        // angles, so consecutive samples of the same object must never jump by 360° (which
        // is what made Tacview spin the object - the "wobble and sudden movement"). A real
        // per-tick turn is far below 180° (the fastest is ~126°), so a step over 181°
        // (the +1 absorbs F2 quantization) can only be an un-unwrapped 360° wrap.
        foreach (var (id, samples) in byId)
            for (var i = 1; i < samples.Count; i++)
            {
                var prev = samples[i - 1].Split('|');
                var cur = samples[i].Split('|');
                var dRoll = Math.Abs(double.Parse(cur[3], CultureInfo.InvariantCulture) - double.Parse(prev[3], CultureInfo.InvariantCulture));
                var dYaw = Math.Abs(double.Parse(cur[5], CultureInfo.InvariantCulture) - double.Parse(prev[5], CultureInfo.InvariantCulture));
                Assert.True(dRoll < 181, $"roll jumped {dRoll:F1}° between samples for {id}");
                Assert.True(dYaw < 181, $"yaw jumped {dYaw:F1}° between samples for {id}");
            }
    }

    [Fact]
    public void Aircraft_Records_Carry_Airframe_Name_And_Callsign()
    {
        var (sim, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 42), 10);
        var aircraftLines = Lines(output).Where(l => l.Contains("Type=Air+FixedWing")).ToArray();
        Assert.NotEmpty(aircraftLines);

        // Every aircraft record carries both Name (the airframe) and CallSign (the radio
        // callsign) - the two are distinct, so both show in TacView's object list.
        Assert.All(aircraftLines, l =>
        {
            Assert.Contains(",Name=", l);
            Assert.Contains(",CallSign=", l);
        });

        // The exported callsigns are exactly the sim's callsigns (e.g. "Viper 1").
        var exported = aircraftLines
            .Select(l => l.Split(',').Single(f => f.StartsWith("CallSign="))["CallSign=".Length..])
            .Distinct()
            .ToHashSet();
        Assert.Equal(sim.Aircraft.Select(a => a.Callsign).ToHashSet(), exported);

        // And the Name is the airframe, not the callsign.
        Assert.All(aircraftLines, l => Assert.Contains(",Name=Fencer", l));
    }

    [Fact]
    public void Missile_And_Ground_Records_Are_Emitted()
    {
        // Run long enough that missiles are launched and ground units are present.
        var (_, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 7), 2_000);
        var lines = Lines(output);

        Assert.Contains(lines, l => l.Contains("Type=Medium+Weapon+Missile"));
        Assert.Contains(lines, l => l.Contains("Ground+"));
        Assert.Contains(lines, l => l.Contains("Type=Heavy+Sea+Watercraft"));
    }

    [Fact]
    public void Events_Are_Emitted_As_Messages()
    {
        var (sim, output) = Run(Scenarios.Skirmish(TestData.Fencer(), 7), 2_000);
        var lines = Lines(output);

        // The battle raises events (at minimum the "Battle start" info); each becomes a
        // Message event. The count must at least cover the sim's own event log.
        var messageEvents = lines.Count(l => l.StartsWith("0,Event=Message|"));
        Assert.True(messageEvents >= sim.Events.Count,
            $"Expected >= {sim.Events.Count} Message events, got {messageEvents}");
    }

    [Fact]
    public void Same_Seed_Produces_Byte_Identical_Output()
    {
        const int seed = 99;
        const int ticks = 500;
        var (_, a) = Run(Scenarios.Skirmish(TestData.Fencer(), seed), ticks);
        var (_, b) = Run(Scenarios.Skirmish(TestData.Fencer(), seed), ticks);
        Assert.Equal(a, b);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void Projectiles_Are_Removed_And_Platforms_Get_Destroyed()
    {
        // Run the modern battle (sixteen mixed airframes) long enough that missiles/bullets
        // die (expire, hit, or leave the area) and that some aircraft are lost. The
        // end-of-life handling must be chosen by object kind: projectiles get a LeftArea
        // event plus a `-<id>` removal line (the line is what actually makes Tacview drop
        // the object from the 3D view - without it a missile hangs frozen where it expired,
        // since Tacview has no wreck model for a Destroyed missile); platforms get
        // Destroyed (wreck).
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        // 10000 ticks (1000 s): long enough that missiles/bullets die and some aircraft are
        // lost, so this reliably includes both projectile ends and platform deaths. (The
        // improved seeker changed the RNG stream, so the battle plays out differently; a
        // longer run is more robust to the exact kill timing.) Seed 7 is chosen for robust
        // lethality: the burn-through model (T3.2(a)) reshaped every battle - jamming
        // degrades the tracks a radar missile would fire on, so BVR kills are rarer and
        // battles lean on close-in IR/gun fights. The previous seed 11 now ends 0 kills,
        // while seed 7 reliably produces five platform deaths (a 40-seed sweep: 36/40 still
        // produce a kill, so lethality is reduced, not collapsed; verified deterministic
        // across runs).
        var (_, output) = Run(Scenarios.ModernBattle(roster, seed: 7).WithMissileCatalog(TestData.MissileCatalog()), 10_000);
        var lines = Lines(output);

        // Collect each object id by type, from its position records.
        var projectile = new HashSet<string>();
        var platform = new HashSet<string>();
        foreach (var l in lines)
        {
            if (l.StartsWith("0,") || !l.Contains(",T=") || !l.Contains(",Type=")) continue;
            var id = l.Split(',')[0];
            if (l.Contains("Type=Medium+Weapon+Missile") || l.Contains("Type=Light+Weapon+Projectile"))
                projectile.Add(id);
            else
                platform.Add(id);
        }

        var leftArea = lines.Where(l => l.StartsWith("0,Event=LeftArea|"))
            .Select(l => l.Split('|')[1].TrimEnd('|')).ToArray();
        var destroyed = lines.Where(l => l.StartsWith("0,Event=Destroyed|"))
            .Select(l => l.Split('|')[1].TrimEnd('|')).ToArray();
        var removed = lines.Where(l => l.StartsWith("-"))
            .Select(l => l[1..]).ToArray();

        // The battle must have ended some of each kind for this to be meaningful.
        Assert.True(leftArea.Length > 0, "expected some projectiles to end (LeftArea)");
        Assert.True(destroyed.Length > 0, "expected some platforms to be destroyed");

        // Every LeftArea id is a projectile; every Destroyed id is a platform.
        Assert.All(leftArea, id => Assert.Contains(id, projectile));
        Assert.All(destroyed, id => Assert.Contains(id, platform));

        // Every projectile that ended gets a removal line, and no platform does.
        Assert.Equal(leftArea.Length, removed.Length);
        Assert.Equal(leftArea.ToHashSet(), removed.ToHashSet());
        Assert.All(removed, id => Assert.DoesNotContain(id, platform));
    }
}

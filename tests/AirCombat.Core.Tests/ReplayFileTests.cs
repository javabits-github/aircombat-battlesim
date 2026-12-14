using System.Text.RegularExpressions;
using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;

namespace AirCombat.Core.Tests;

/// <summary>
/// C6: the replay file - the seed + input log of a headless battle plus its recorded
/// <see cref="BattleFingerprint"/>. These tests pin the round trip (capture -> save ->
/// load -> verify), the loader's validation (the same ranges the command line enforces),
/// and the byte-identity check itself: the same inputs rebuild the same battle
/// (fingerprint matches), while a different seed, a tampered hash, or a corrupt file
/// does not.
/// </summary>
public class ReplayFileTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>A fully specified valid replay JSON (the field under test is swapped per case).</summary>
    private const string ValidJson =
        """{"format":2,"scenario":"skirmish","seed":1234,"ticks":100,"scale":1.0,"launchPct":1.0,"sensorPct":null,"simSeconds":10.0,"eventCount":5,"fingerprint":"37ad51624c6194688418977724a6b1d88df789fd88cc06c4ca614d5520fc7b64","inputs":[]}""";

    private static BattleSimulation Skirmish(int seed, int ticks)
    {
        var sim = Scenarios.Skirmish(TestData.Fencer(), seed)
            .WithMissileCatalog(TestData.MissileCatalog())
            .Build();
        for (var i = 0; i < ticks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }

    // --- Capture ----------------------------------------------------------------------

    [Fact]
    public void From_Captures_The_Inputs_And_The_Recorded_Outcome()
    {
        var sim = Skirmish(1234, 100);
        var file = ReplayFile.From(sim, ticksRun: 100, "skirmish", 1234,
            map: "ridge", scale: 2.0, launchPct: 0.9, sensorPct: 0.8, weather: "storm");

        // The inputs pass through as recorded.
        Assert.Equal(ReplayFile.CurrentFormat, file.Format);
        Assert.Equal("skirmish", file.Scenario);
        Assert.Equal(1234, file.Seed);
        Assert.Equal("ridge", file.Map);
        Assert.Equal(2.0, file.Scale);
        Assert.Equal(0.9, file.LaunchPct);
        Assert.Equal(0.8, file.SensorPct);
        Assert.Equal("storm", file.Weather);

        // The outcome is read off the simulation.
        Assert.Equal(100, file.Ticks);
        Assert.Equal(sim.Time, file.SimSeconds);
        Assert.Equal(sim.Events.Count, file.EventCount);
        Assert.Equal(sim.Result, file.Result);
        Assert.Equal(BattleFingerprint.Of(sim), file.Fingerprint);
        Assert.Matches("^[0-9a-f]{64}$", file.Fingerprint);
    }

    // --- Save / load round trip ---------------------------------------------------------

    [Fact]
    public void Save_Then_Load_Round_Trips()
    {
        var sim = Skirmish(1234, 100);
        var file = ReplayFile.From(sim, 100, "skirmish", 1234, null, 1.0, 1.0, null, null);

        var path = Path.GetTempFileName();
        try
        {
            file.Save(path);
            var text = File.ReadAllText(path);
            Assert.Contains("\"scenario\"", text); // camelCase keys, like the data files
            Assert.Contains("\"launchPct\"", text);
            Assert.Contains("\"fingerprint\"", text);

            var loaded = ReplayFile.Load(path);
            // Records compare the input log's list by reference; compare it element-wise
            // (the entries are records and compare by value) and the rest field by field.
            Assert.Equal(file with { Inputs = loaded.Inputs }, loaded);
            Assert.Equal(file.Inputs, loaded.Inputs);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Save_Then_Load_Round_Trips_The_Input_Log()
    {
        // Format 2's payload: a recorded manual session's input log survives the file
        // round trip field for field (enums as strings, flight values, orders).
        var sim = Skirmish(1234, 100);
        var file = ReplayFile.From(sim, 100, "skirmish", 1234, null, 1.0, 1.0, null, null);
        var withInputs = file with
        {
            Inputs =
            [
                new InputLogEntry
                {
                    Tick = 12,
                    Flight = { new ManualFlightRecord { Aircraft = 7, Manual = true, Turn = 0.4, Throttle = 0.8, Afterburner = true } },
                    Commands = { new ManualCommandRecord { Aircraft = 7, Kind = ManualCommandKind.LaunchIr } },
                    Orders = { new OrderInputRecord { Squadron = "Blue", Faction = Faction.Blue, Kind = OrderKind.Engage, TargetId = 3 } },
                },
                new InputLogEntry { Tick = 40, Flight = { new ManualFlightRecord { Aircraft = 7, Manual = false } } },
            ],
        };

        var path = Path.GetTempFileName();
        try
        {
            withInputs.Save(path);
            var text = File.ReadAllText(path);
            Assert.Contains("\"LaunchIr\"", text); // enums write as readable strings
            Assert.Contains("\"manual\": false", text); // the release record is explicit

            var loaded = ReplayFile.Load(path);
            Assert.Equal(withInputs.Format, loaded.Format);
            Assert.Equal(withInputs.Inputs.Count, loaded.Inputs.Count);
            for (var i = 0; i < withInputs.Inputs.Count; i++)
            {
                // The entries are compared field by field (the log entry is a class with
                // mutable lists; its record members compare by value).
                Assert.Equal(withInputs.Inputs[i].Tick, loaded.Inputs[i].Tick);
                Assert.Equal(withInputs.Inputs[i].Flight, loaded.Inputs[i].Flight);
                Assert.Equal(withInputs.Inputs[i].Commands, loaded.Inputs[i].Commands);
                Assert.Equal(withInputs.Inputs[i].Orders, loaded.Inputs[i].Orders);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Load_Missing_File_Throws()
    {
        var missing = Path.Combine(Path.GetTempPath(), "no-such-replay-" + Guid.NewGuid().ToString("N") + ".acrep");
        Assert.Throws<FileNotFoundException>(() => ReplayFile.Load(missing));
    }

    // --- Validation ----------------------------------------------------------------------

    [Fact]
    public void Load_Rejects_Invalid_Json()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson("{not json"));
        Assert.Contains("not valid", ex.Message);
    }

    [Fact]
    public void Load_Rejects_Missing_Required_Fields()
    {
        var json = """{"format":1,"seed":1234,"ticks":100,"fingerprint":"37ad51624c6194688418977724a6b1d88df789fd88cc06c4ca614d5520fc7b64"}""";
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("not valid", ex.Message); // the wrapped JsonException names the missing member
    }

    [Fact]
    public void Load_Rejects_An_Unsupported_Format()
    {
        // Format 1 is the pre-M1 headless record: it fails loudly (the format message),
        // not silently misread - the format-bump convention the docstring documents.
        var json = ValidJson.Replace("\"format\":2", "\"format\":1");
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("format", ex.Message);
    }

    [Fact]
    public void Load_Rejects_A_Malformed_Fingerprint()
    {
        var json = ValidJson.Replace(
            "\"fingerprint\":\"37ad51624c6194688418977724a6b1d88df789fd88cc06c4ca614d5520fc7b64\"",
            "\"fingerprint\":\"not-a-hash\"");
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("fingerprint", ex.Message);
    }

    // --- Input-log validation (format 2) ------------------------------------------------

    [Fact]
    public void Load_Rejects_An_Input_Tick_Below_One()
    {
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":0,"flight":[],"commands":[],"orders":[]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("tick below 1", ex.Message);
    }

    [Fact]
    public void Load_Rejects_Duplicate_Input_Ticks()
    {
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":1,"flight":[],"commands":[],"orders":[]},{"tick":1,"flight":[],"commands":[],"orders":[]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("more than one entry for tick 1", ex.Message);
    }

    [Fact]
    public void Load_Rejects_An_Input_Out_Of_Range_Field()
    {
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":1,"flight":[{"aircraft":7,"manual":true,"turn":0,"climb":0,"roll":0,"throttle":1.5,"afterburner":false}],"commands":[],"orders":[]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("throttle outside 0..1", ex.Message);
    }

    [Fact]
    public void Load_Rejects_An_Order_Without_A_Squadron()
    {
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":1,"flight":[],"commands":[],"orders":[{"squadron":"","faction":"Blue","kind":"Hold"}]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("no squadron name", ex.Message);
    }

    [Fact]
    public void Load_Rejects_An_Order_Point_That_Is_Not_A_Triple()
    {
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":1,"flight":[],"commands":[],"orders":[{"squadron":"Blue","faction":"Blue","kind":"Move","point":[1,2]}]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("not a triple", ex.Message);
    }

    [Fact]
    public void Load_Rejects_An_Unknown_Command_Kind()
    {
        // Enums read as strings: an unknown value fails at parse time (the loader family's
        // convention), not with a hand-rolled check.
        var json = ValidJson.Replace("\"inputs\":[]",
            """ "inputs":[{"tick":1,"flight":[],"commands":[{"aircraft":7,"kind":"LaunchNuclear"}],"orders":[]}] """);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains("not valid", ex.Message); // the wrapped JsonException names the bad value
    }

    [Theory]
    [InlineData("\"ticks\":100", "\"ticks\":-1", "tick")]
    [InlineData("\"scale\":1.0", "\"scale\":0", "scale")]
    [InlineData("\"scale\":1.0", "\"scale\":-2", "scale")]
    [InlineData("\"launchPct\":1.0", "\"launchPct\":0", "launch-pct")]
    [InlineData("\"launchPct\":1.0", "\"launchPct\":1.5", "launch-pct")]
    [InlineData("\"sensorPct\":null", "\"sensorPct\":-0.1", "sensor-pct")]
    [InlineData("\"sensorPct\":null", "\"sensorPct\":1.5", "sensor-pct")]
    [InlineData("\"simSeconds\":10.0", "\"simSeconds\":-5", "sim-seconds")]
    [InlineData("\"eventCount\":5", "\"eventCount\":-3", "event count")]
    public void Load_Rejects_Out_Of_Range_Fields(string from, string to, string expectedInMessage)
    {
        // The same ranges the command line enforces (scale > 0, launch/sensor pct in
        // (0,1], non-negative counts): a hand-edited file outside them is rejected at
        // load, not silently replayed into a bogus battle.
        var json = ValidJson.Replace(from, to);
        var ex = Assert.Throws<InvalidDataException>(() => ReplayFile.LoadJson(json));
        Assert.Contains(expectedInMessage, ex.Message);
    }

    // --- The byte-identity check ----------------------------------------------------------

    [Fact]
    public void Matches_When_The_Same_Battle_Is_Rebuilt()
    {
        // The determinism contract in one assertion: the same inputs rebuild the same
        // battle, so the recorded fingerprint matches the replayed one.
        var recorded = Skirmish(1234, 100);
        var file = ReplayFile.From(recorded, 100, "skirmish", 1234, null, 1.0, 1.0, null, null);

        Assert.True(file.Matches(recorded)); // the recording battle itself
        Assert.True(file.Matches(Skirmish(1234, 100))); // a fresh rebuild from the same inputs
    }

    [Fact]
    public void Does_Not_Match_A_Different_Seed()
    {
        // A different seed is a different battle (the same divergence the determinism
        // canary pins): a replay recorded under one seed does not verify under another.
        var file = ReplayFile.From(Skirmish(1234, 2_000), 2_000, "skirmish", 1234, null, 1.0, 1.0, null, null);
        Assert.False(file.Matches(Skirmish(4321, 2_000)));
    }

    [Fact]
    public void Does_Not_Match_A_Tampered_Fingerprint()
    {
        var sim = Skirmish(1234, 100);
        var file = ReplayFile.From(sim, 100, "skirmish", 1234, null, 1.0, 1.0, null, null);
        var tampered = file with { Fingerprint = file.Fingerprint[..63] + (file.Fingerprint[63] == 'a' ? 'b' : 'a') };
        Assert.False(tampered.Matches(sim));
    }
}
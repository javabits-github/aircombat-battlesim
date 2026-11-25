using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="Program.FitFrame"/>, which sizes the terminal frame to the console
/// window. The frame is: header + map + "Squadrons:" + one line per squadron + "Events:" +
/// event lines + controls, i.e. <c>mapRows + eventLines + squadronCount + 4</c> lines.
///
/// The invariant under test: the frame must never be taller than the window. A taller frame
/// scrolls the console every frame and misaligns the full-screen redraw — this is what broke
/// the 12-squadron modern scenario, whose chrome is 21 lines, not the ~15 the old constant
/// assumed. The map absorbs the slack; the event log shrinks only if the window is too short
/// for the map's floor.
/// </summary>
public class FitFrameTests
{
    private const int Cols = 110;

    /// <summary>The rendered frame height: header, map, "Squadrons:", one line per squadron, "Events:", events, controls.</summary>
    private static int FrameHeight(int mapRows, int eventLines, int squadronCount)
        => mapRows + eventLines + squadronCount + 4;

    // --- The frame must fit the window ------------------------------------------

    [Theory]
    [InlineData(24, 4)]    // skirmish in a small console
    [InlineData(24, 12)]   // modern (12 squadrons) in a small console — the reported bug
    [InlineData(30, 12)]   // modern in a typical console
    [InlineData(40, 12)]   // modern in a tall console
    [InlineData(50, 12)]   // modern in a very tall console
    [InlineData(20, 4)]    // skirmish in a very short console
    public void Frame_Fits_The_Window(int windowHeight, int squadronCount)
    {
        var (mapRows, eventLines) = Program.FitFrame(windowHeight, squadronCount);

        Assert.True(mapRows >= 4, $"map should keep its {mapRows}-row floor");
        Assert.InRange(eventLines, 1, 5);
        Assert.True(
            FrameHeight(mapRows, eventLines, squadronCount) <= windowHeight,
            $"frame is {FrameHeight(mapRows, eventLines, squadronCount)} lines but the window is {windowHeight}");
    }

    // --- The skirmish display is unchanged ---------------------------------------

    [Fact]
    public void Skirmish_In_A_24_Row_Window_Is_Unchanged()
    {
        // The old sizing was mapRows = max(8, W - 15) with 5 event lines, which for a
        // 24-row window and 4 squadrons gave (9, 5). The new sizing must reproduce it.
        var (mapRows, eventLines) = Program.FitFrame(24, 4);

        Assert.Equal(9, mapRows);
        Assert.Equal(5, eventLines);
    }

    // --- The event log honors maxEvents ------------------------------------------

    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim() => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = 40_000, Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0),
            RedBase = new Vec3(36_000, 36_000, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    [Fact]
    public void RenderFrame_Shows_Only_The_Most_Recent_Events()
    {
        var sim = NewSim();
        var leader = new Aircraft(sim.NextId())
        {
            Callsign = "Blue",
            Faction = Faction.Blue,
            Model = ConvModel(),
            Loadout = new Loadout(),
            Pos = new Vec3(10_000, 20_000, 5_000),
            Heading = 0,
            Speed = 300,
            Fuel = 2_000,
        };
        var squadron = new Squadron { Name = "Viper", Faction = Faction.Blue };
        squadron.Members.Add(leader);
        sim.Squadrons.Add(squadron);

        for (var i = 1; i <= 5; i++)
            sim.Events.Add(new SimEvent(i, SimEventType.Info, $"event {i}"));

        var r = new IsoRenderer(sim, Cols, 24, maxEvents: 3, useColor: false);
        var frame = r.RenderFrame(selectedSquadron: 0);
        var lines = frame.Split('\n');

        // The three most recent events are shown, in order, and the two oldest are not.
        Assert.DoesNotContain("event 1", frame);
        Assert.DoesNotContain("event 2", frame);
        Assert.Contains("event 3", frame);
        Assert.Contains("event 4", frame);
        Assert.Contains("event 5", frame);

        // The controls line is the last line of the frame, right after the event log
        // (the frame ends with a newline, so the split has a trailing empty element).
        Assert.Equal("1-99 sel  e engage  m move  h hold  r rtb  p pause  +/- spd  k/l scroll  z/x zoom  wasd pan  q quit", lines[^2]);
        Assert.Contains("event 5", lines[^3]);
    }
}

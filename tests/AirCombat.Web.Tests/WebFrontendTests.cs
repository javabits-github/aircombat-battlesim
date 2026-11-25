using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// Tests for the web front-end's C# logic — the parts that a browser can't be asked to prove:
/// the embedded data loading (<see cref="DataCatalog"/>), the map projection
/// (<see cref="MapProjection"/>), the rendering rules (<see cref="MapRenderer"/>), and the
/// sim→frame bridge (<see cref="BattleRunner"/>). Together these pin that the viewer consumes
/// the simulation correctly and deterministically.
/// </summary>
public class WebFrontendTests
{
    // --- DataCatalog ---------------------------------------------------------

    [Fact]
    public void DataCatalog_Loads_Aircraft_And_Missiles_From_Embedded_Resources()
    {
        var data = new DataCatalog();

        // The Fencer is the skirmish airframe; the full roster and missile catalog load too.
        Assert.True(data.Aircraft.ContainsKey("Fencer"));
        Assert.True(data.Aircraft.Count >= 17, $"expected >= 17 aircraft, got {data.Aircraft.Count}");
        Assert.True(data.Missiles.Missiles.Count >= 19, $"expected >= 19 missiles, got {data.Missiles.Missiles.Count}");
    }

    // --- MapProjection -------------------------------------------------------

    [Fact]
    public void Projection_Puts_South_West_At_Bottom_Left_And_Center_At_Center()
    {
        // A square 40×40 map into a 1000-unit view: scale 0.025, no offset.
        var p = new MapProjection(40_000, 40_000, view: 1000);

        // (0,0) is south-west → bottom-left of the view.
        Assert.Equal(0, p.X(0), 6);
        Assert.Equal(1000, p.Y(0), 6);
        // (W,D) is north-east → top-right.
        Assert.Equal(1000, p.X(40_000), 6);
        Assert.Equal(0, p.Y(40_000), 6);
        // The map center → the view center.
        Assert.Equal(500, p.X(20_000), 6);
        Assert.Equal(500, p.Y(20_000), 6);
    }

    [Fact]
    public void Projection_Centers_A_NonSquare_Map()
    {
        // A 40×20 map: the uniform scale fits the width, leaving vertical slack that is
        // centered (so the map is not distorted).
        var p = new MapProjection(40_000, 20_000, view: 1000);
        Assert.Equal(500, p.X(20_000), 6); // horizontal center
        Assert.Equal(500, p.Y(10_000), 6); // vertical center (of the 20k depth)
    }

    // --- MapRenderer ---------------------------------------------------------

    private static FrameData TestFrame() => new()
    {
        MapWidth = 40_000,
        MapDepth = 40_000,
        BlueBaseX = 4_000, BlueBaseY = 4_000,
        RedBaseX = 36_000, RedBaseY = 36_000,
        Entities = new[]
        {
            new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, Faction = (int)Faction.Blue, X = 10_000, Y = 10_000, Z = 8_000, Alive = true, Heading = 0 },
            new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, Faction = (int)Faction.Red, X = 20_000, Y = 20_000, Z = 0, Alive = false },
            new EntityData { Id = 3, Kind = (int)EntityKind.Missile, Faction = (int)Faction.Blue, X = 15_000, Y = 15_000, Alive = true },
            new EntityData { Id = 4, Kind = (int)EntityKind.Missile, Faction = (int)Faction.Blue, X = 15_000, Y = 15_000, Alive = false },
        },
    };

    [Fact]
    public void Renderer_Draws_Live_Aircraft_Skips_Dead_Missiles()
    {
        var drawables = MapRenderer.Render(TestFrame());

        // Live aircraft + dead-aircraft wreck + live missile = 3 (the dead missile is skipped).
        Assert.Equal(3, drawables.Count);
        Assert.Contains(drawables, d => d.Shape == "aircraft");
        Assert.Contains(drawables, d => d.Shape == "wreck");
        Assert.Contains(drawables, d => d.Shape == "missile");
        Assert.DoesNotContain(drawables, d => d.Id == 4); // dead missile not drawn
    }

    [Fact]
    public void Renderer_Colors_Aircraft_By_Faction()
    {
        var drawables = MapRenderer.Render(TestFrame());
        var aircraft = drawables.Single(d => d.Shape == "aircraft");
        Assert.Equal("#3b82f6", aircraft.Fill); // blue
    }

    [Fact]
    public void Renderer_Scales_Aircraft_Size_By_Altitude()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Z = 0, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.Aircraft, X = 20_000, Y = 20_000, Z = 15_000, Alive = true },
            },
        };
        var (low, high) = (MapRenderer.Render(frame)[0], MapRenderer.Render(frame)[1]);
        // At 15 km the jet is twice the size of one at sea level.
        Assert.Equal(low.Size * 2, high.Size, 3);
    }

    [Fact]
    public void Renderer_Paints_Ground_Before_Aircraft()
    {
        var frame = new FrameData
        {
            MapWidth = 40_000, MapDepth = 40_000,
            Entities = new[]
            {
                new EntityData { Id = 1, Kind = (int)EntityKind.Aircraft, X = 10_000, Y = 10_000, Alive = true },
                new EntityData { Id = 2, Kind = (int)EntityKind.GroundStation, X = 5_000, Y = 5_000, Alive = true },
            },
        };
        var drawables = MapRenderer.Render(frame);
        // Ground (layer 0) is painted before aircraft (layer 2), so aircraft overdraw it.
        Assert.True(drawables[0].Layer < drawables[^1].Layer);
        Assert.Equal("ground", drawables[0].Shape);
        Assert.Equal("aircraft", drawables[^1].Shape);
    }

    // --- BattleRunner --------------------------------------------------------

    [Fact]
    public void BuildFrame_Reports_Map_Bases_And_Entities()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var frame = runner.BuildFrame();

        Assert.Equal(40_000, frame.MapWidth, 3);
        Assert.Equal(40_000, frame.MapDepth, 3);
        Assert.Equal(4_000, frame.BlueBaseX, 3);
        Assert.Equal(36_000, frame.RedBaseX, 3);
        // The frame carries every entity the sim reports.
        Assert.Equal(runner.Sim.AllEntities.Count(), frame.Entities.Length);
    }

    [Fact]
    public void Skirmish_Fields_Four_Squadrons_Of_Four()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        var aircraft = runner.Sim.Aircraft.Count;
        Assert.Equal(16, aircraft); // 4 squadrons × 4 aircraft
    }

    [Fact]
    public void Step_Advances_Battle_Time()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 1);
        for (var i = 0; i < 10; i++) runner.Step();
        Assert.Equal(1.0, runner.Sim.Time, 6); // 10 × 0.1 s
    }

    [Fact]
    public void BuildFrame_Is_Deterministic_For_A_Given_Seed()
    {
        var data = new DataCatalog();
        var a = new BattleRunner(data, "skirmish", seed: 42);
        var b = new BattleRunner(data, "skirmish", seed: 42);

        for (var i = 0; i < 50; i++) { a.Step(); b.Step(); }

        var fa = a.BuildFrame();
        var fb = b.BuildFrame();
        Assert.Equal(fa.Time, fb.Time, 9);
        Assert.Equal(fa.Entities.Length, fb.Entities.Length);
        for (var i = 0; i < fa.Entities.Length; i++)
        {
            Assert.Equal(fa.Entities[i].X, fb.Entities[i].X, 6);
            Assert.Equal(fa.Entities[i].Y, fb.Entities[i].Y, 6);
            Assert.Equal(fa.Entities[i].Z, fb.Entities[i].Z, 6);
        }
    }

    [Fact]
    public void BuildFrame_Reflects_Motion_Over_Time()
    {
        var runner = new BattleRunner(new DataCatalog(), "skirmish", seed: 7);
        var sumX0 = runner.BuildFrame().Entities.Where(e => e.Kind == (int)EntityKind.Aircraft).Sum(e => e.X);

        for (var i = 0; i < 100; i++) runner.Step(); // 10 s of battle

        var sumX1 = runner.BuildFrame().Entities.Where(e => e.Kind == (int)EntityKind.Aircraft).Sum(e => e.X);
        Assert.NotEqual(sumX0, sumX1, 3); // the aircraft moved
    }
}

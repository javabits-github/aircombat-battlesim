using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using AirCombat.Web;

namespace AirCombat.Web.Tests;

/// <summary>
/// K2 - the scenario editor's logic: the inverse projection (<see cref="MapProjection.Unproject"/>),
/// the editor state (<see cref="ScenarioEditor"/> - add/remove, hit test, drag clamp,
/// build), and the acceptance round-trip: an edited scenario exports to the scenario JSON
/// format, re-resolves against the same rosters, and rebuilds the <i>same</i> battle -
/// the same fingerprint, not merely the same shape.
///
/// <para>The drag chain is pinned end to end without a browser: hit-test the symbol
/// where it is drawn (lifted by its altitude), convert the cursor back to the ground
/// plane with the altitude compensation (<see cref="ScenarioEditor.WorldUnderCursor"/>),
/// move - the symbol stays under the cursor. The whole editor is pure C# following the
/// MapView/MapProjection pattern; the Razor component keeps only the mouse bookkeeping
/// and the JS-interop calls.</para>
/// </summary>
public class ScenarioEditorTests
{
    private const double Tick = 0.1;

    // --- Unproject: the inverse of Project on the ground plane --------------------------

    [Theory]
    [InlineData(0, 0)]
    [InlineData(40_000, 0)]
    [InlineData(0, 40_000)]
    [InlineData(40_000, 40_000)]
    [InlineData(20_000, 20_000)]
    [InlineData(12_345, 6_789)]
    public void Unproject_Inverts_Project_On_The_Ground_Plane(double x, double y)
    {
        var proj = new MapProjection(40_000, 40_000);

        var (vx, vy) = proj.Project(x, y);
        var (ux, uy) = proj.Unproject(vx, vy);

        Assert.Equal(x, ux, 3); // millimetre tolerance over a 40 km box
        Assert.Equal(y, uy, 3);
    }

    [Fact]
    public void Unproject_Undoes_The_View_Zoom_And_Pan()
    {
        var proj = new MapProjection(400_000, 400_000);
        var view = new MapView(1000);
        view.ZoomBy(3.0);
        view.PanTo(120, -80);
        view.ApplyTo(proj);

        var (vx, vy) = proj.Project(180_000, 90_000);
        var (x, y) = proj.Unproject(vx, vy);

        Assert.Equal(180_000, x, 3);
        Assert.Equal(90_000, y, 3);
    }

    // --- The editor state: add / remove / defaults --------------------------------------

    [Fact]
    public void Add_Units_Get_Faction_Flavoured_Unique_Defaults()
    {
        var editor = new ScenarioEditor();
        var data = new DataCatalog();
        var f16 = data.Aircraft["F-16 Fighting Falcon"];

        var blue1 = editor.AddSquadron(Faction.Blue, f16, 1_000, 2_000);
        var blue2 = editor.AddSquadron(Faction.Blue, f16, 3_000, 4_000);
        var red1 = editor.AddSquadron(Faction.Red, data.Aircraft["MiG-29 Fulcrum"], 5_000, 6_000);

        Assert.Equal("Blue Flight", blue1.Name);
        Assert.Equal("Blue Flight 2", blue2.Name);
        Assert.Equal("Red Flight", red1.Name);
        Assert.Equal(3, editor.Squadrons.Count);

        var sam = editor.AddGroundUnit(Faction.Blue, 7_000, 8_000);
        Assert.Equal("Blue SAM 1", sam.Name);
        Assert.Equal(GroundUnitKind.SamSite, sam.Kind);

        var ship = editor.AddShip(Faction.Red, 9_000, 10_000);
        Assert.Equal("Red Ship 1", ship.Name);
        Assert.Equal(0, ship.Missiles); // unarmed by default (the M9-era invariant)

        var traffic = editor.AddCivilian(Faction.Blue, data.Aircraft["KC-135R Stratotanker"], 1_000, 9_000);
        Assert.Equal("Traffic 1", traffic.Name);
    }

    [Fact]
    public void Remove_Drops_The_Selected_Unit_And_Ignores_Stale_Selection()
    {
        var editor = new ScenarioEditor();
        var f16 = new DataCatalog().Aircraft["F-16 Fighting Falcon"];
        editor.AddSquadron(Faction.Blue, f16, 0, 0);
        editor.AddSquadron(Faction.Red, f16, 1_000, 1_000);
        editor.AddGroundUnit(Faction.Blue, 2_000, 2_000);

        editor.Remove(new EditorSelection(EditorUnitKind.Squadron, 0));
        Assert.Single(editor.Squadrons);
        Assert.Equal(Faction.Red, editor.Squadrons[0].Faction);

        // A stale selection (an index that no longer exists) is a no-op, not a crash.
        editor.Remove(new EditorSelection(EditorUnitKind.Ground, 5));
        editor.Remove(new EditorSelection(EditorUnitKind.Ship, 0));
        Assert.Single(editor.GroundUnits);
        Assert.Empty(editor.Ships);
    }

    // --- Hit test + drag: the symbol stays under the cursor ------------------------------

    [Fact]
    public void HitTest_Finds_The_Unit_Where_It_Is_Drawn_Lifted_By_Its_Altitude()
    {
        var editor = new ScenarioEditor();
        var f16 = new DataCatalog().Aircraft["F-16 Fighting Falcon"];
        editor.AddSquadron(Faction.Blue, f16, 20_000, 20_000, altitude: 8_000);
        editor.AddGroundUnit(Faction.Red, 30_000, 30_000);

        var proj = new MapProjection(40_000, 40_000);

        // The squadron's symbol is drawn at its altitude: a click there hits it...
        var (px, py) = proj.Project(20_000, 20_000, 8_000);
        var hit = editor.HitTest(proj, px, py, radiusView: 12);
        Assert.Equal(new EditorSelection(EditorUnitKind.Squadron, 0), hit);

        // ...while a click on its ground point (8 km below on screen) misses - the pick
        // radius is far smaller than the lift.
        var (gx, gy) = proj.Project(20_000, 20_000, 0);
        Assert.Null(editor.HitTest(proj, gx, gy, radiusView: 12));

        // The ground unit hits at its own (z = 0) position.
        var (sx, sy) = proj.Project(30_000, 30_000, 0);
        Assert.Equal(new EditorSelection(EditorUnitKind.Ground, 0), editor.HitTest(proj, sx, sy, radiusView: 12));

        // Empty space hits nothing - a viewBox corner, far from every symbol (the map
        // centre would NOT be empty: the centre-placed squadron is drawn there, lifted).
        Assert.Null(editor.HitTest(proj, 5, 5, radiusView: 12));
    }

    [Fact]
    public void HitTest_Picks_The_Nearest_Of_Several()
    {
        var editor = new ScenarioEditor();
        var f16 = new DataCatalog().Aircraft["F-16 Fighting Falcon"];
        editor.AddSquadron(Faction.Blue, f16, 10_000, 10_000);
        editor.AddSquadron(Faction.Red, f16, 30_000, 30_000);

        var proj = new MapProjection(40_000, 40_000);
        var (px, py) = proj.Project(28_000, 28_000, 8_000); // near the Red squadron

        Assert.Equal(new EditorSelection(EditorUnitKind.Squadron, 1), editor.HitTest(proj, px, py, radiusView: 40));
    }

    [Fact]
    public void Drag_Chain_Keeps_The_Symbol_Under_The_Cursor()
    {
        var editor = new ScenarioEditor();
        var f16 = new DataCatalog().Aircraft["F-16 Fighting Falcon"];
        var s = editor.AddSquadron(Faction.Blue, f16, 20_000, 20_000, altitude: 8_000);
        var proj = new MapProjection(40_000, 40_000);

        // Grab the symbol where it is drawn...
        var (px, py) = proj.Project(s.X, s.Y, s.Altitude);
        var sel = editor.HitTest(proj, px, py, radiusView: 12);
        Assert.Equal(new EditorSelection(EditorUnitKind.Squadron, 0), sel);

        // ...convert the cursor to the ground plane with the altitude compensation...
        var (wx, wy) = ScenarioEditor.WorldUnderCursor(proj, px, py, s.Altitude);
        Assert.Equal(s.X, wx, 3); // the grab point is the unit's own position
        Assert.Equal(s.Y, wy, 3);

        // ...and move: the symbol follows the cursor exactly.
        var (tx, ty) = proj.Project(15_000, 25_000, s.Altitude); // a new screen point
        var (mx, my) = ScenarioEditor.WorldUnderCursor(proj, tx, ty, s.Altitude);
        editor.MoveTo(sel!.Value, mx, my, proj.MapWidth, proj.MapDepth);
        Assert.Equal(15_000, s.X, 3);
        Assert.Equal(25_000, s.Y, 3);
        Assert.Equal(8_000, s.Altitude); // the altitude is untouched by the drag
    }

    [Fact]
    public void MoveTo_Clamps_To_The_Map_Bounds_And_ClampAll_Pulls_Units_In()
    {
        var editor = new ScenarioEditor();
        var f16 = new DataCatalog().Aircraft["F-16 Fighting Falcon"];
        var s = editor.AddSquadron(Faction.Blue, f16, 20_000, 20_000);
        editor.AddGroundUnit(Faction.Red, -5_000, 45_000); // outside, from the start

        editor.MoveTo(new EditorSelection(EditorUnitKind.Squadron, 0), -500, 40_500, 40_000, 40_000);
        Assert.Equal(0, s.X);
        Assert.Equal(40_000, s.Y);

        editor.ClampAll(40_000, 40_000);
        Assert.Equal(0, editor.GroundUnits[0].X);
        Assert.Equal(40_000, editor.GroundUnits[0].Y);
    }

    // --- Build: the editor state -> the scenario specs ------------------------------------

    [Fact]
    public void BuildScenario_Maps_The_Editor_State_To_The_Specs()
    {
        var data = new DataCatalog();
        var editor = new ScenarioEditor
        {
            ScenarioName = "Test Bed",
            Era = Era.ColdWar,
            Seed = 4242,
            Iff = true,
            LaunchRangePct = 0.9,
            SensorRangePct = 0.85,
        };

        var harm = data.Missiles.Find("AGM-88E")!;
        var su30 = data.Aircraft["Su-30SM Flanker-H"];
        var s = editor.AddSquadron(Faction.Blue, su30, 40_000, 40_000, altitude: 7_000);
        s.Count = 2;
        s.Skill = 0.8;
        s.Order = OrderKind.Move;
        s.Waypoint = new Vec3(200_000, 200_000, 7_000);
        s.Loadout = new Loadout(500, 60, 60).WithMissile(harm, 4);
        editor.AddSquadron(Faction.Red, data.Aircraft["MiG-29 Fulcrum"], 360_000, 360_000);
        var g = editor.AddGroundUnit(Faction.Blue, 50_000, 60_000);
        g.Kind = GroundUnitKind.Radar;
        g.RadarRange = 90_000;
        editor.AddShip(Faction.Blue, 100_000, 30_000);
        editor.AddCivilian(Faction.Blue, data.Aircraft["KC-135R Stratotanker"], 20_000, 200_000);

        var area = BattleArea.ForEra(Era.Modern);
        var scenario = editor.BuildScenario(area, data.Missiles);

        Assert.Equal("Test Bed", scenario.Name);
        Assert.Equal(Era.ColdWar, scenario.Era);
        Assert.Same(area, scenario.Area);
        Assert.Same(data.Missiles, scenario.MissileCatalog);
        Assert.Equal(4242, scenario.Seed);
        Assert.True(scenario.Iff);
        Assert.Equal(0.9, scenario.LaunchRangePct);
        Assert.Equal(0.85, scenario.SensorRangePct);

        Assert.Equal(2, scenario.Squadrons.Count);
        var strike = scenario.Squadrons[0];
        Assert.Equal(new Vec3(40_000, 40_000, 7_000), strike.Start);
        Assert.Equal(OrderKind.Move, strike.Order.Kind);
        Assert.Equal(new Vec3(200_000, 200_000, 7_000), strike.Order.Point);
        Assert.Same(s.Loadout, strike.Loadout); // the override rides through
        Assert.Equal(2, strike.Count);
        Assert.Equal(0.8, strike.Skill);

        var ground = Assert.Single(scenario.GroundUnits);
        Assert.Equal(GroundUnitKind.Radar, ground.Kind);
        Assert.Equal(90_000, ground.RadarRange);
        Assert.Equal(new Vec3(50_000, 60_000, 0), ground.Position);
        Assert.Single(scenario.Ships);
        var civilian = Assert.Single(scenario.Civilians);
        Assert.Equal(new Vec3(20_000, 200_000, 9_000), civilian.Start); // the default transit altitude
    }

    // --- The acceptance round-trip: edit -> export -> re-resolve -> the SAME battle ----------

    [Fact]
    public void Edited_Scenario_RoundTrips_Through_Json_To_The_Same_Battle()
    {
        var data = new DataCatalog();
        var editor = new ScenarioEditor { ScenarioName = "Round Trip", Seed = 555_001 };

        // A strike squadron with an explicit loadout override and a Move waypoint - the
        // full surface the editor's property panel produces (not just airframe defaults).
        var strike = editor.AddSquadron(Faction.Blue, data.Aircraft["F-16 Fighting Falcon"], 40_000, 40_000);
        strike.Count = 2;
        strike.Skill = 0.8;
        strike.Order = OrderKind.Move;
        strike.Waypoint = new Vec3(200_000, 200_000, 7_000);
        strike.Loadout = new Loadout(300, 120, 120).WithMissile(data.Missiles.Find("AGM-88E")!, 4);

        editor.AddSquadron(Faction.Red, data.Aircraft["MiG-29 Fulcrum"], 360_000, 360_000);
        editor.AddGroundUnit(Faction.Blue, 30_000, 35_000);
        editor.AddShip(Faction.Red, 300_000, 60_000);
        var traffic = editor.AddCivilian(Faction.Blue, data.Aircraft["KC-135R Stratotanker"], 20_000, 200_000);
        traffic.Speed = 240;

        // The era-default map: the editor builds with a null area, the export carries no
        // map field, and the resolver leaves the area null (the era default on build).
        // Both sides field the same catalog (the editor's build carries it; the resolver
        // receives it) - the round-trip compares like with like.
        var direct = editor.BuildScenario(area: null, data.Missiles);
        var json = ScenarioLoader.ToJson(direct);
        Assert.DoesNotContain("\"map\"", json);

        var resolved = ScenarioLoader.Resolve(ScenarioLoader.LoadJson(json), data.Aircraft, data.Missiles);
        Assert.Null(resolved.Area);

        var a = direct.Build();
        var b = resolved.Build();
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b)); // identical spawn state

        for (var i = 0; i < 500; i++) { a.Tick(Tick); b.Tick(Tick); }
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b)); // and as they run
    }
}

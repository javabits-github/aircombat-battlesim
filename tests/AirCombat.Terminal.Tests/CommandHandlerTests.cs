using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using AirCombat.Terminal;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="CommandHandler"/>'s squadron selection. Squadrons are selected by
/// typing their 1-based number; a lone digit selects a single-digit squadron, and a
/// two-digit number (e.g. "10") selects a double-digit squadron. Because a single digit is
/// ambiguous (squadron 1 vs the start of "10"), digits are buffered and committed either on
/// the next non-digit key or after a short pause - so the modern scenario's squadrons 10-12
/// are reachable (the old handler only handled '1'-'9').
///
/// The tests drive the internal <c>HandleKey</c>/<c>TickBuffer</c> directly (no console), so
/// they pin the selection logic without depending on <c>Console.ReadKey</c>. The <c>Process</c>
/// tests use a scripted <see cref="IInput"/> to verify the input seam (that <c>Process</c>
/// reads every pending key from the front-end's input surface, not the console directly).
/// </summary>
public class CommandHandlerTests
{
    private static BattleSimulation NewSim(int squadronCount, double width = 40_000, double depth = 40_000)
    {
        var sim = new BattleSimulation(1234)
        {
            Area = new BattleArea
            {
                Width = width, Depth = depth,
                BlueBase = new Vec3(width * 0.10, depth * 0.10, 0),
                RedBase = new Vec3(width * 0.90, depth * 0.90, 0),
            },
            Weather = Weather.Clear(),
        };
        for (var i = 0; i < squadronCount; i++)
            sim.Squadrons.Add(new Squadron
            {
                Name = $"Squadron {i + 1}",
                Faction = i % 2 == 0 ? Faction.Blue : Faction.Red,
            });
        return sim;
    }

    [Fact]
    public void Single_Digit_Selects_The_Matching_Squadron()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '3');
        cmd.HandleKey(sim, 'h'); // a non-digit key commits the buffered number

        Assert.Equal(2, cmd.SelectedSquadron); // "3" -> index 2
    }

    [Fact]
    public void Two_Digits_Select_A_Double_Digit_Squadron()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, '0');
        cmd.HandleKey(sim, 'h'); // commit "10"

        Assert.Equal(9, cmd.SelectedSquadron); // "10" -> index 9
    }

    [Fact]
    public void Number_Then_Order_Key_Selects_And_Orders()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, 'e'); // commit "11" (squadron 11) and then engage

        Assert.Equal(10, cmd.SelectedSquadron);
        Assert.Equal(OrderKind.Engage, sim.Squadrons[10].Order.Kind);
    }

    [Fact]
    public void Single_Digit_Then_Order_Key_Orders_That_Squadron()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '2');
        cmd.HandleKey(sim, 'e'); // commit "2" (squadron 2) and then engage

        Assert.Equal(1, cmd.SelectedSquadron);
        Assert.Equal(OrderKind.Engage, sim.Squadrons[1].Order.Kind);
    }

    [Fact]
    public void Out_Of_Range_Number_Is_Ignored()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, 'h'); // select squadron 1 (index 0)
        Assert.Equal(0, cmd.SelectedSquadron);

        cmd.HandleKey(sim, '9');
        cmd.HandleKey(sim, '9');
        cmd.HandleKey(sim, 'h'); // "99" is out of range -> selection unchanged

        Assert.Equal(0, cmd.SelectedSquadron);
    }

    [Fact]
    public void Zero_Is_Not_A_Valid_Squadron()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '2');
        cmd.HandleKey(sim, 'h'); // select squadron 2 (index 1)
        Assert.Equal(1, cmd.SelectedSquadron);

        cmd.HandleKey(sim, '0');
        cmd.HandleKey(sim, 'h'); // "0" -> index -1, out of range -> unchanged

        Assert.Equal(1, cmd.SelectedSquadron);
    }

    [Fact]
    public void An_Idle_Buffer_Commits_After_The_Pause()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, '0'); // buffer "10"; not committed yet
        Assert.Equal(0, cmd.SelectedSquadron); // still the default (squadron 1)

        for (var i = 0; i < CommandHandler.CommitDelayFrames; i++)
            cmd.TickBuffer(sim);

        Assert.Equal(9, cmd.SelectedSquadron); // committed once the pause elapsed
    }

    [Fact]
    public void Single_Digit_Is_Bounded_By_The_Squadron_Count()
    {
        var sim = NewSim(4); // a skirmish-sized roster
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '4');
        cmd.HandleKey(sim, 'h'); // select squadron 4 (index 3)
        Assert.Equal(3, cmd.SelectedSquadron);

        cmd.HandleKey(sim, '5');
        cmd.HandleKey(sim, 'h'); // "5" is out of range (only 4) -> unchanged

        Assert.Equal(3, cmd.SelectedSquadron);
    }

    [Fact]
    public void Uppercase_Keys_Are_Treated_As_Lowercase()
    {
        // Caps Lock / Shift make Console.ReadKey().KeyChar uppercase; the handler must still
        // work (a player with Caps Lock on was previously unable to quit, pause, or issue any
        // order, because the switch matched only lowercase).
        var sim = NewSim(4);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, 'P'); // uppercase pause
        Assert.True(cmd.PauseToggled);

        cmd.HandleKey(sim, 'E'); // uppercase engage (no squadron selected -> squadron 1)
        Assert.Equal(OrderKind.Engage, sim.Squadrons[0].Order.Kind);

        cmd.HandleKey(sim, 'Q'); // uppercase quit
        Assert.True(cmd.Quit);
    }

    // --- Process: the input seam -------------------------------------------------

    /// <summary>A scripted <see cref="IInput"/>: returns the given keys in order, then reports none left.</summary>
    private sealed class FakeInput : IInput
    {
        private readonly Queue<char> _keys;
        public FakeInput(params char[] keys) => _keys = new Queue<char>(keys);
        public bool KeyAvailable => _keys.Count > 0;
        public char ReadKeyChar() => _keys.Dequeue();
    }

    [Fact]
    public void Process_Reads_All_Pending_Keys_From_The_Input()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        // "10" then "h": Process must read every pending key (not just the first) and apply
        // it - selecting squadron 10 and issuing a hold order.
        cmd.Process(sim, new FakeInput('1', '0', 'h'));

        Assert.Equal(9, cmd.SelectedSquadron); // "10" -> index 9
        Assert.Equal(OrderKind.Hold, sim.Squadrons[9].Order.Kind);
    }

    [Fact]
    public void Process_Quits_On_Q()
    {
        var sim = NewSim(4);
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput('q'));

        Assert.True(cmd.Quit);
    }

    // --- Auto-fit view -----------------------------------------------------------

    [Fact]
    public void AutoFit_Fits_The_View_To_The_Live_Action()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        // Two aircraft 20 km apart, centered on the map, at 8 km altitude.
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(190_000, 200_000, 8_000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(210_000, 200_000, 8_000)));
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput()); // no keys: just the auto-fit

        // The box is 20 km wide (0 deep, 0 tall): the fitting zoom is (400+400)/20 = 20x,
        // clamped to the 16x manual cap. The view centers on the box, including altitude.
        Assert.Equal(16.0, cmd.Zoom, 1);
        Assert.Equal(200_000, cmd.PanX, 0);
        Assert.Equal(200_000, cmd.PanY, 0);
        Assert.Equal(8_000, cmd.PanZ, 0);
    }

    [Fact]
    public void AutoFit_Zoom_Is_Proportional_To_The_Action_Spread()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        // A 100 km spread -> zoom = 800/100 = 8x (unclamped).
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(150_000, 200_000, 8_000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(250_000, 200_000, 8_000)));
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput());

        Assert.Equal(8.0, cmd.Zoom, 1);
        Assert.Equal(200_000, cmd.PanX, 0);
        Assert.Equal(200_000, cmd.PanY, 0);
    }

    [Fact]
    public void AutoFit_Includes_Missiles_In_The_Box()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(200_000, 200_000, 8_000)));
        // A missile 60 km ahead of its aircraft extends the box to 60 km.
        sim.Missiles.Add(new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 1,
            Faction = Faction.Blue,
            Pos = new Vec3(260_000, 200_000, 8_000),
        });
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput());

        // Box: x 200k..260k -> 60 km span -> zoom = 800/60 ~ 13.3x. The view centers on the
        // box (between the aircraft and the missile), not on the aircraft alone.
        Assert.Equal(800_000.0 / 60_000.0, cmd.Zoom, 2);
        Assert.Equal(230_000, cmd.PanX, 0);
        Assert.Equal(200_000, cmd.PanY, 0);
    }

    [Fact]
    public void AutoFit_With_No_Live_Aircraft_Falls_Back_To_The_Whole_Map()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        var dead = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000));
        dead.Alive = false;
        sim.Aircraft.Add(dead);
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput());

        Assert.Equal(1.0, cmd.Zoom, 1);
        Assert.Equal(200_000, cmd.PanX, 0);
        Assert.Equal(200_000, cmd.PanY, 0);
        Assert.Equal(0, cmd.PanZ, 0);
    }

    [Fact]
    public void Manual_View_Keys_Disable_AutoFit()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(150_000, 200_000, 8_000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(250_000, 200_000, 8_000)));
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput()); // frame 1: auto-fit -> 8x
        Assert.Equal(8.0, cmd.Zoom, 1);

        cmd.Process(sim, new FakeInput('z')); // frame 2: zoom in from the fit -> 16x, manual
        Assert.False(cmd.AutoFit);
        Assert.Equal(16.0, cmd.Zoom, 1);

        // The action moves; the manual view must not follow it.
        sim.Aircraft[0].Pos = new Vec3(10_000, 10_000, 8_000);
        sim.Aircraft[1].Pos = new Vec3(30_000, 30_000, 8_000);
        cmd.Process(sim, new FakeInput());

        Assert.Equal(16.0, cmd.Zoom, 1); // frozen: no re-fit
        Assert.Equal(200_000, cmd.PanX, 0); // still centered where it was
    }

    [Fact]
    public void Pan_Keys_Disable_AutoFit()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput('w')); // pan north -> manual view

        Assert.False(cmd.AutoFit);
        Assert.Equal(200_000 + 400_000 * 0.05, cmd.PanY, 1); // 5% of the map, north of center
    }

    [Fact]
    public void F_Key_Reenables_AutoFit()
    {
        var sim = NewSim(0, width: 400_000, depth: 400_000);
        sim.Aircraft.Add(NewAircraft(sim, Faction.Blue, new Vec3(150_000, 200_000, 8_000)));
        sim.Aircraft.Add(NewAircraft(sim, Faction.Red, new Vec3(250_000, 200_000, 8_000)));
        var cmd = new CommandHandler();

        cmd.Process(sim, new FakeInput('z')); // manual view
        Assert.False(cmd.AutoFit);

        // The action moves far away; the manual view is still where it was.
        sim.Aircraft[0].Pos = new Vec3(300_000, 300_000, 8_000);
        sim.Aircraft[1].Pos = new Vec3(320_000, 300_000, 8_000);

        cmd.Process(sim, new FakeInput('f')); // re-enable auto-fit

        Assert.True(cmd.AutoFit);
        Assert.Equal(310_000, cmd.PanX, 0); // the view snapped to the new action
        Assert.Equal(300_000, cmd.PanY, 0);
    }
}

using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="CommandHandler"/>'s squadron selection. Squadrons are selected by
/// typing their 1-based number; a lone digit selects a single-digit squadron, and a
/// two-digit number (e.g. "10") selects a double-digit squadron. Because a single digit is
/// ambiguous (squadron 1 vs the start of "10"), digits are buffered and committed either on
/// the next non-digit key or after a short pause — so the modern scenario's squadrons 10–12
/// are reachable (the old handler only handled '1'–'9').
///
/// The tests drive the internal <c>HandleKey</c>/<c>TickBuffer</c> directly (no console), so
/// they pin the selection logic without depending on <c>Console.ReadKey</c>. The <c>Process</c>
/// tests use a scripted <see cref="IInput"/> to verify the input seam (that <c>Process</c>
/// reads every pending key from the front-end's input surface, not the console directly).
/// </summary>
public class CommandHandlerTests
{
    private static BattleSimulation NewSim(int squadronCount)
    {
        var sim = new BattleSimulation(1234)
        {
            Area = new BattleArea
            {
                Width = 40_000, Depth = 40_000,
                BlueBase = new Vec3(4_000, 4_000, 0),
                RedBase = new Vec3(36_000, 36_000, 0),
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

        Assert.Equal(2, cmd.SelectedSquadron); // "3" → index 2
    }

    [Fact]
    public void Two_Digits_Select_A_Double_Digit_Squadron()
    {
        var sim = NewSim(12);
        var cmd = new CommandHandler();

        cmd.HandleKey(sim, '1');
        cmd.HandleKey(sim, '0');
        cmd.HandleKey(sim, 'h'); // commit "10"

        Assert.Equal(9, cmd.SelectedSquadron); // "10" → index 9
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
        cmd.HandleKey(sim, 'h'); // "99" is out of range → selection unchanged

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
        cmd.HandleKey(sim, 'h'); // "0" → index -1, out of range → unchanged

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
        cmd.HandleKey(sim, 'h'); // "5" is out of range (only 4) → unchanged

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

        cmd.HandleKey(sim, 'E'); // uppercase engage (no squadron selected → squadron 1)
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
        // it — selecting squadron 10 and issuing a hold order.
        cmd.Process(sim, new FakeInput('1', '0', 'h'));

        Assert.Equal(9, cmd.SelectedSquadron); // "10" → index 9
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
}

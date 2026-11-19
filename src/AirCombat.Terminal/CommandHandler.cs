using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;

namespace AirCombat.Terminal;

/// <summary>
/// Reads keyboard input and translates it into squadron orders and game controls.
/// The player is a general: they pick a squadron and issue a general order; the AI
/// pilots execute it.
/// </summary>
public sealed class CommandHandler
{
    /// <summary>The index of the squadron currently selected for orders.</summary>
    public int SelectedSquadron { get; private set; }
    /// <summary>Set when the player quits (ends the game loop).</summary>
    public bool Quit { get; private set; }
    /// <summary>Set when the player toggles pause this poll.</summary>
    public bool PauseToggled { get; internal set; }
    /// <summary>Net speed steps this poll (+ = faster, - = slower); accumulated from held keys.</summary>
    public int SpeedChange { get; internal set; }

    /// <summary>Consume all pending key input, applying it to the simulation.</summary>
    public void Process(BattleSimulation sim)
    {
        while (Console.KeyAvailable)
        {
            var key = Console.ReadKey(intercept: true).KeyChar;
            HandleKey(sim, key);
        }
    }

    private void HandleKey(BattleSimulation sim, char key)
    {
        switch (key)
        {
            case 'q':
                Quit = true;
                break;
            case 'p':
                PauseToggled = true;
                break;
            case '+' or '=':
                SpeedChange += 1; // accumulate: a held key queues several repeat events
                break;
            case '-':
                SpeedChange -= 1;
                break;
            case var k when k >= '1' && k <= '9':
                var idx = k - '1';
                if (idx < sim.Squadrons.Count) SelectedSquadron = idx;
                break;
            case 'e':
                OrderSelected(sim, OrderKind.Engage);
                break;
            case 'm':
                OrderSelected(sim, OrderKind.Move);
                break;
            case 'h':
                OrderSelected(sim, OrderKind.Hold);
                break;
            case 'r':
                OrderSelected(sim, OrderKind.Rtb);
                break;
        }
    }

    private void OrderSelected(BattleSimulation sim, OrderKind kind)
    {
        if (SelectedSquadron >= sim.Squadrons.Count) return;
        var s = sim.Squadrons[SelectedSquadron];

        var order = kind switch
        {
            OrderKind.Engage => new SquadronOrder
            {
                Kind = kind,
                // Task point: the nearest detected enemy contact, else the area center.
                Point = NearestContactPoint(sim, s) ?? sim.Area.Center,
            },
            OrderKind.Move => new SquadronOrder { Kind = kind, Point = sim.Area.Center },
            _ => new SquadronOrder { Kind = kind },
        };
        s.SetOrder(sim, order);
    }

    /// <summary>The nearest enemy contact in the squadron leader's sensor picture.</summary>
    private static Vec3? NearestContactPoint(BattleSimulation sim, Squadron s)
    {
        var leader = s.Leader;
        if (leader == null) return null;

        Vec3? best = null;
        var bestD = double.MaxValue;
        foreach (var c in leader.Contacts)
            if (c.Range < bestD) { bestD = c.Range; best = c.EstimatedPosition; }
        return best;
    }
}

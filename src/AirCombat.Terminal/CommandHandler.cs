using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;

namespace AirCombat.Terminal;

/// <summary>
/// Reads keyboard input and translates it into squadron orders and game controls.
/// The player is a general: they pick a squadron and issue a general order; the AI
/// pilots execute it.
///
/// Squadrons are selected by typing their number (1-based): a lone "1" selects
/// squadron 1, "10" selects squadron 10, and so on. Because a single digit is
/// ambiguous (is "1" squadron 1, or the start of "10"?), digits are buffered and the
/// number is committed either when the next (non-digit) key arrives or after a short
/// pause — so "10" then "e" selects squadron 10 and immediately engages.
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

    // Multi-digit squadron selection: the digits typed so far (-1 = none) and how many
    // frames it has been since the buffer last changed (for the commit pause).
    private int _squadronBuffer = -1;
    private int _bufferAge;

    /// <summary>Frames of no new digit before a buffered squadron number is committed.</summary>
    internal const int CommitDelayFrames = 5;

    /// <summary>Consume all pending key input, applying it to the simulation.</summary>
    public void Process(BattleSimulation sim)
    {
        while (Console.KeyAvailable)
        {
            var key = Console.ReadKey(intercept: true).KeyChar;
            HandleKey(sim, key);
        }
        TickBuffer(sim);
    }

    /// <summary>Handle a single key. Exposed (internal) so the key logic is unit-testable.</summary>
    internal void HandleKey(BattleSimulation sim, char key)
    {
        // Case-insensitive: Console.ReadKey().KeyChar is uppercase when Shift is held or
        // Caps Lock is on, so lowercase first — otherwise a player with Caps Lock on cannot
        // quit, pause, or issue any order (the switch below matches only lowercase).
        key = char.ToLowerInvariant(key);

        // A buffered squadron number is committed before any non-digit key, so "10" then
        // "e" selects squadron 10 and then engages (no need to wait out the commit pause).
        if (!IsDigit(key))
            CommitBuffer(sim);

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
            case var k when IsDigit(k):
                BufferDigit(k - '0');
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

    /// <summary>
    /// Advance the commit pause by one frame; commit a buffered squadron number once it has
    /// been idle long enough. Called once per render frame from <see cref="Process"/>.
    /// Exposed (internal) so the commit pause is unit-testable.
    /// </summary>
    internal void TickBuffer(BattleSimulation sim)
    {
        if (_squadronBuffer < 0) return;
        if (++_bufferAge >= CommitDelayFrames)
            CommitBuffer(sim);
    }

    /// <summary>Buffer a typed digit (up to two; squadron numbers are small).</summary>
    private void BufferDigit(int digit)
    {
        var next = _squadronBuffer < 0 ? digit : _squadronBuffer < 10 ? _squadronBuffer * 10 + digit : _squadronBuffer;
        if (next != _squadronBuffer)
        {
            _squadronBuffer = next;
            _bufferAge = 0; // any change restarts the commit pause
        }
    }

    /// <summary>Commit the buffered squadron number (1-based) to the selection, if in range.</summary>
    private void CommitBuffer(BattleSimulation sim)
    {
        if (_squadronBuffer < 0) return;
        var idx = _squadronBuffer - 1; // 1-based input → 0-based index
        if (idx >= 0 && idx < sim.Squadrons.Count)
            SelectedSquadron = idx;
        _squadronBuffer = -1;
        _bufferAge = 0;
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

    private static bool IsDigit(char k) => k >= '0' && k <= '9';
}

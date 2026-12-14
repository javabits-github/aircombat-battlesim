using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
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
/// pause - so "10" then "e" selects squadron 10 and immediately engages.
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
    /// <summary>
    /// How far back from the most recent event the log is scrolled (0 = the most recent
    /// events). The renderer clamps it to the available history, so this can grow past it
    /// harmlessly (a held key queues several steps).
    /// </summary>
    public int EventScroll { get; private set; }
    /// <summary>The view zoom factor (1 = the whole map fits the frame; &gt;1 magnifies).</summary>
    public double Zoom { get; private set; } = 1.0;
    /// <summary>The view's world center X (meters, east) - the point the frame is centered on.</summary>
    public double PanX { get; private set; }
    /// <summary>The view's world center Y (meters, north) - the point the frame is centered on.</summary>
    public double PanY { get; private set; }
    /// <summary>The view's world center Z (meters, up) - the altitude the frame is centered on.</summary>
    public double PanZ { get; private set; }
    /// <summary>
    /// When true (the default), the view auto-fits the live action each frame: it centers on
    /// the bounding box of the live aircraft and missiles and zooms so that box fills the
    /// frame - so a 400 km battle is watchable without manual zooming. Any manual view key
    /// (z/x zoom, w/a/s/d pan) switches this off; <c>f</c> switches it back on.
    /// </summary>
    public bool AutoFit { get; private set; } = true;
    /// <summary>Set once the pan center has been initialized to the map center.</summary>
    private bool _viewCentered;

    // Multi-digit squadron selection: the digits typed so far (-1 = none) and how many
    // frames it has been since the buffer last changed (for the commit pause).
    private int _squadronBuffer = -1;
    private int _bufferAge;

    /// <summary>Frames of no new digit before a buffered squadron number is committed.</summary>
    internal const int CommitDelayFrames = 5;

    /// <summary>
    /// Consume all pending key input, applying it to the simulation. Keys are read from
    /// <paramref name="input"/> (the front-end's input surface) rather than the console
    /// directly, so the command logic runs against any input source.
    /// </summary>
    public void Process(BattleSimulation sim, IInput input)
    {
        // Center the view on the map the first time we see the sim (the pan starts on the
        // map center; the player can then zoom/pan with z/x and w/a/s/d).
        if (!_viewCentered)
        {
            var c = sim.Area.Center;
            PanX = c.X;
            PanY = c.Y;
            PanZ = 0;
            _viewCentered = true;
        }
        while (input.KeyAvailable)
        {
            HandleKey(sim, input.ReadKeyChar());
        }
        TickBuffer(sim);
        // Auto-fit runs after the keys: a manual view key pressed this frame switches it
        // off, and 'f' re-enables it (the fit then snaps the view back to the action).
        if (AutoFit)
            FitToAction(sim);
    }

    /// <summary>Handle a single key. Exposed (internal) so the key logic is unit-testable.</summary>
    internal void HandleKey(BattleSimulation sim, char key)
    {
        // Case-insensitive: Console.ReadKey().KeyChar is uppercase when Shift is held or
        // Caps Lock is on, so lowercase first - otherwise a player with Caps Lock on cannot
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
            case 'k':
                EventScroll += 1; // scroll the event log up (older events)
                break;
            case 'l':
                EventScroll = Math.Max(0, EventScroll - 1); // scroll down (toward the newest)
                break;
            case 'z':
                AutoFit = false; // a manual view key takes over from the auto-fit
                Zoom = Math.Min(Zoom * 2, 16); // zoom in (capped at 16x)
                break;
            case 'x':
                AutoFit = false;
                Zoom = Math.Max(Zoom / 2, 1); // zoom out (floored at 1x = the whole map)
                break;
            case 'w':
                AutoFit = false;
                PanY += PanStep(sim); // pan north
                break;
            case 's':
                AutoFit = false;
                PanY -= PanStep(sim); // pan south
                break;
            case 'a':
                AutoFit = false;
                PanX -= PanStep(sim); // pan west
                break;
            case 'd':
                AutoFit = false;
                PanX += PanStep(sim); // pan east
                break;
            case 'f':
                AutoFit = true; // resume the auto-fit view (it snaps back to the action)
                break;
        }
    }

    /// <summary>
    /// Fit the view to the live action: center on the bounding box of the live aircraft and
    /// missiles and zoom so the box fills the frame - the same region the whole map fills at
    /// 1x, so a 400 km battle is watchable without manual zooming. The isometric projection
    /// spans (bw+bd) columns and (bw+bd+alt)/2 rows per meter of box, and the base scale
    /// fits (w+d) columns and (w+d)/2 rows, so the fitting zoom is (w+d)/(bw+bd+alt) -
    /// independent of the frame size. Clamped to the manual zoom range (1-16x). With no
    /// live aircraft or missiles (the battle is over) the view falls back to the whole map.
    /// </summary>
    private void FitToAction(BattleSimulation sim)
    {
        var w = sim.Area.Width;
        var d = sim.Area.Depth;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var any = false;
        foreach (var e in sim.AllEntities)
        {
            if (!e.Alive || e.Kind is not (EntityKind.Aircraft or EntityKind.Missile)) continue;
            any = true;
            var p = e.Pos;
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;
            if (p.Z < minZ) minZ = p.Z;
            if (p.Z > maxZ) maxZ = p.Z;
        }
        if (!any)
        {
            Zoom = 1.0;
            PanX = w * 0.5;
            PanY = d * 0.5;
            PanZ = 0;
            return;
        }
        var span = Math.Max(maxX - minX + (maxY - minY) + (maxZ - minZ), 1.0);
        Zoom = Math.Clamp((w + d) / span, 1.0, 16.0);
        PanX = (minX + maxX) * 0.5;
        PanY = (minY + maxY) * 0.5;
        PanZ = (minZ + maxZ) * 0.5;
    }

    /// <summary>
    /// The pan step in world meters: 5% of the visible area per key press. The visible area
    /// shrinks as the zoom grows, so the step scales down with the zoom - a consistent
    /// on-screen pan at every zoom level.
    /// </summary>
    private double PanStep(BattleSimulation sim)
    {
        var mapSize = Math.Max(sim.Area.Width, sim.Area.Depth);
        return mapSize * 0.05 / Zoom;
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
        var idx = _squadronBuffer - 1; // 1-based input -> 0-based index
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
                Point = s.NearestContactPoint() ?? sim.Area.Center,
            },
            OrderKind.Move => new SquadronOrder
            {
                Kind = kind,
                // Move to the nearest detected contact (reposition toward the action) if the
                // leader sees one, else fall back to the area center. (Always going to the
                // center was not useful - a squadron ordered to "move" just drifted to a fixed
                // point regardless of where the fight was.)
                Point = s.NearestContactPoint() ?? sim.Area.Center,
            },
            _ => new SquadronOrder { Kind = kind },
        };
        s.SetOrder(sim, order);
    }

    private static bool IsDigit(char k) => k >= '0' && k <= '9';
}

using System.Globalization;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;

namespace AirCombat.Terminal;

/// <summary>
/// Renders the battle as an isometric ASCII picture. The rectangular map is projected
/// to a character grid with a 2:1 isometric transform (a diamond), auto-fitted to the
/// map size so a WWII and a modern area both fill the same screen. Altitude lifts a
/// symbol up the screen. Depth-sorted so nearer objects overdraw farther ones.
/// </summary>
public sealed class IsoRenderer
{
    private readonly BattleSimulation _sim;
    private readonly int _cols;
    private readonly int _mapRows;
    // The projection scale and origin are mutable: SetView recomputes them when the player
    // zooms or pans (the base scale fits the whole map; zoom/pan re-derive the view).
    private double _scaleX, _scaleY;
    private int _originCol, _originRow;
    private readonly int _maxEvents;
    private readonly bool _useColor;

    // T3.4(f): the frame is product output - invariant culture, so a comma-decimal console
    // renders the same numbers (and the frame-structure tests assert on them).
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Per-frame render buffers, allocated once and reused: RenderMap re-inits them every
    // frame instead of allocating the grid/color arrays (and the drawable list and the
    // line builder) on the hot render path.
    private readonly char[,] _grid;
    private readonly int[,] _color;
    private readonly List<(Vec3 pos, char ch, int col)> _items;
    private readonly System.Text.StringBuilder _sb;

    /// <summary>The map's frame margin in cells (kept clear of the window edge).</summary>
    private const int Margin = 2;

    // ANSI color indices.
    private const int CDefault = 0, CBlue = 1, CRed = 2, CDim = 3, CGreen = 4, CYellow = 5, CCyan = 6;
    private static readonly string[] Ansi =
    {
        "\x1b[0m", "\x1b[34m", "\x1b[31m", "\x1b[2m", "\x1b[32m", "\x1b[33m", "\x1b[36m",
    };

    /// <summary>
    /// Create a renderer for a battle, auto-fitted to the map size.
    /// <paramref name="cols"/> is the terminal width in characters, <paramref name="mapRows"/>
    /// the number of rows the map diamond occupies, <paramref name="maxEvents"/> the number
    /// of event-log lines shown (the most recent), and <paramref name="useColor"/> toggles
    /// ANSI color (disable for terminals without color support).
    /// </summary>
    public IsoRenderer(BattleSimulation sim, int cols = 110, int mapRows = 24, int maxEvents = 5, bool useColor = true)
    {
        _sim = sim;
        _cols = cols;
        _mapRows = mapRows;
        _maxEvents = maxEvents;
        _useColor = useColor;
        _grid = new char[_mapRows, _cols];
        _color = new int[_mapRows, _cols];
        _items = new List<(Vec3 pos, char ch, int col)>();
        _sb = new System.Text.StringBuilder(_mapRows * (_cols + 2));

        // Start fitted to the whole map (zoom 1x, centered on the map center).
        SetView(1.0, sim.Area.Width * 0.5, sim.Area.Depth * 0.5);
    }

    /// <summary>
    /// Set the view: a <paramref name="zoom"/> factor (1 = the whole map fits the frame;
    /// &gt;1 magnifies) and a <paramref name="panX"/>/<paramref name="panY"/>/<paramref name="panZ"/>
    /// world center (meters) that the view is centered on. Recomputes the projection scale
    /// and origin so the pan point lands on the frame center at the given zoom. This is what
    /// makes a 12-squadron battle over 40 km inspectable: zoom in to see individual aircraft
    /// and pan to follow the action, instead of the whole map being a handful of glyphs.
    /// <paramref name="panZ"/> (default 0 = the ground plane) centers the view on an
    /// altitude: the projection lifts a symbol by z/2*scale, so centering on the action's
    /// altitude keeps a high-altitude fight in the middle of the frame.
    /// </summary>
    public void SetView(double zoom, double panX, double panY, double panZ = 0)
    {
        var w = _sim.Area.Width;
        var d = _sim.Area.Depth;
        // The base scale fits the whole map into the usable frame (after the margin). The
        // usable span is clamped to at least 1 cell so a very short or narrow window
        // (mapRows/cols <= 2*Margin) doesn't collapse the diamond to a zero scale.
        var usableCols = Math.Max(1, _cols - 2 * Margin);
        var usableRows = Math.Max(1, _mapRows - 2 * Margin);
        var baseScaleX = usableCols / (w + d);
        var baseScaleY = usableRows / ((w + d) / 2);
        _scaleX = baseScaleX * zoom;
        _scaleY = baseScaleY * zoom;
        // Center the view on the pan point: it must land on the frame center. (At zoom 1
        // with the pan point at the map center this reproduces the original auto-fit origin.)
        _originCol = (int)(_cols / 2.0 - (panX - panY) * _scaleX);
        _originRow = (int)(_mapRows / 2.0 - ((panX + panY) * 0.5 - panZ * 0.5) * _scaleY);
    }

    /// <summary>
    /// Project a world position (meters, X=east Y=north Z=up) to a character cell on the
    /// isometric grid: a 2:1 diamond (ix = x-y, iy = (x+y)/2) with altitude lifting the
    /// symbol up the screen. Exposed (internal) so the projection is unit-testable.
    /// </summary>
    internal (int col, int row) Project(Vec3 p)
    {
        var ix = p.X - p.Y;
        var iy = (p.X + p.Y) * 0.5 - p.Z * 0.5; // altitude lifts up the screen
        return ((int)(ix * _scaleX) + _originCol, (int)(iy * _scaleY) + _originRow);
    }

    private bool InBounds(int row, int col) => row >= 0 && row < _mapRows && col >= 0 && col < _cols;

    /// <summary>Render just the isometric map area.</summary>
    public string RenderMap()
    {
        // Re-init the reused buffers (allocated once in the constructor).
        for (var r = 0; r < _mapRows; r++)
            for (var c = 0; c < _cols; c++) { _grid[r, c] = ' '; _color[r, c] = 0; }

        // Ground reference grid (sparse dots).
        var step = Math.Max(1_000, Math.Min(_sim.Area.Width, _sim.Area.Depth) / 8);
        for (var x = 0.0; x <= _sim.Area.Width; x += step)
            for (var y = 0.0; y <= _sim.Area.Depth; y += step)
            {
                var (c, r) = Project(new Vec3(x, y, 0));
                if (InBounds(r, c) && _grid[r, c] == ' ') { _grid[r, c] = '·'; _color[r, c] = CDim; }
            }

        // SAM threat envelopes (dim circles in the site's faction color).
        foreach (var e in _sim.AllEntities)
        {
            if (e is not SamSite s || !s.Alive) continue;
            var fc = s.Faction == Faction.Blue ? CBlue : CRed;
            for (var i = 0; i < 72; i++)
            {
                var ang = i / 72.0 * 2 * Math.PI;
                var p = s.Position + new Vec3(Math.Cos(ang) * s.Missile.LaunchRange, Math.Sin(ang) * s.Missile.LaunchRange, 0);
                var (c, r) = Project(p);
                if (InBounds(r, c) && _grid[r, c] == ' ') { _grid[r, c] = '·'; _color[r, c] = fc; }
            }
        }

        // Depth-sorted drawables (nearer = larger x+y, drawn last). The bases are always
        // drawn; every other object comes from the unified entity view, dispatched by kind,
        // so a new EntityKind needs a new case in DrawableFor (not a new per-collection loop).
        _items.Clear();
        _items.Add((_sim.Area.BlueBase, 'B', CBlue));
        _items.Add((_sim.Area.RedBase, 'R', CRed));
        foreach (var e in _sim.AllEntities)
        {
            if (!e.Alive) continue;
            var (pos, ch, c) = DrawableFor(e);
            if (ch != '\0') _items.Add((pos, ch, c));
        }

        _items.Sort((p, q) => (p.pos.X + p.pos.Y + p.pos.Z * 0.1).CompareTo(q.pos.X + q.pos.Y + q.pos.Z * 0.1));
        foreach (var (pos, ch, c) in _items)
        {
            var (col, row) = Project(pos);
            if (InBounds(row, col)) { _grid[row, col] = ch; _color[row, col] = c; }
        }

        _sb.Clear();
        for (var r = 0; r < _mapRows; r++)
        {
            var lastColor = -1;
            for (var c = 0; c < _cols; c++)
            {
                if (_useColor && _color[r, c] != lastColor)
                {
                    _sb.Append(Ansi[_color[r, c]]);
                    lastColor = _color[r, c];
                }
                _sb.Append(_grid[r, c]);
            }
            if (_useColor && lastColor != 0) _sb.Append(Ansi[0]);
            _sb.Append('\n');
        }
        return _sb.ToString();
    }

    /// <summary>
    /// The glyph and color for a live entity, dispatched by <see cref="EntityKind"/>. This is
    /// the single place that maps a kind to its picture, so adding an <c>EntityKind</c> means
    /// adding a case here rather than a new per-collection loop in <see cref="RenderMap"/>.
    /// Returns a <c>'\0'</c> glyph for a kind the renderer has no symbol for (not drawn).
    /// </summary>
    private (Vec3 pos, char ch, int col) DrawableFor(IEntity e)
    {
        var pos = e.Pos;
        return e.Kind switch
        {
            EntityKind.Aircraft => (pos, e.Faction == Faction.Blue ? 'b' : 'r', e.Faction == Faction.Blue ? CBlue : CRed),
            EntityKind.Missile => (pos, '*', CDim),
            EntityKind.Bullet => (pos, ':', CDim),
            EntityKind.Ship => (pos, 'W', e.Faction == Faction.Blue ? CBlue : CRed),
            // Ground units (stations + vehicles) are drawn by their concrete role.
            EntityKind.GroundStation or EntityKind.GroundVehicle => e switch
            {
                GroundRadar => (pos, '+', CGreen),
                SamSite s => (pos, 'S', s.Faction == Faction.Blue ? CBlue : CRed),
                // A mobile ground vehicle (MaxSpeed > 0) is drawn distinctly.
                _ => (pos, 'v', e.Faction == Faction.Blue ? CBlue : CRed),
            },
            _ => (pos, '\0', 0),
        };
    }

    /// <summary>
    /// Render the full frame: header, map, squadron status, events, controls.
    /// <paramref name="speed"/> and <paramref name="paused"/> are the game loop's playback
    /// state, shown in the header so the player has explicit feedback (otherwise the only
    /// cue that pause/speed changed is the picture freezing or moving faster).
    /// </summary>
    public string RenderFrame(int selectedSquadron, double speed = 1.0, bool paused = false, int eventScroll = 0)
    {
        var sb = new System.Text.StringBuilder();
        var t = (int)_sim.Time;
        var clock = $"{(t / 3600).ToString("00", Inv)}:{(t / 60 % 60).ToString("00", Inv)}:{(t % 60).ToString("00", Inv)}";
        var mode = paused ? "PAUSED" : $"{speed.ToString("0.#", Inv)}×";

        sb.Append($"AirCombat — {_sim.Area.Name}   T+{clock}   {_sim.Weather.Summary}   [{mode}]\n");
        sb.Append(RenderMap());

        // Squadron status.
        sb.Append("Squadrons:\n");
        var i = 0;
        foreach (var s in _sim.Squadrons)
        {
            i++;
            var alive = s.Members.Count(m => m.Alive);
            var total = s.Members.Count;
            var leader = s.Leader;
            var sel = i - 1 == selectedSquadron ? ">" : " ";
            var stats = leader != null
                ? $"spd {DisplayUnits.Knots(leader.Speed).ToString("F0", Inv),4}kt  alt {DisplayUnits.Feet(leader.Altitude).ToString("F0", Inv),5}ft  fuel {leader.Fuel.ToString("F0", Inv),5}  {string.Join(" ", leader.Loadout.Missiles.Select(ml => $"{ml.Count}{ml.Type.Name}"))} {leader.Loadout.GunAmmo}G"
                : "— wiped out —";
            // The index is a fixed-width field ({i,2} -> "[ 1]" ... "[12]") so single- and
            // double-digit squadron numbers keep every following column aligned.
            sb.Append($"{sel}[{i,2}] {s.Name,-12} {s.Faction,-4} {alive}/{total}  {s.Order.Kind,-7} {stats}\n");
        }

        // Event log (most recent last, or scrolled back by eventScroll). Radio calls are
        // highlighted in cyan. The scroll is clamped to the available history, so a held
        // key (which queues several steps) can't scroll past the oldest event.
        sb.Append("Events:\n");
        var events = _sim.Events;
        var maxScroll = Math.Max(0, events.Count - _maxEvents);
        var scroll = Math.Clamp(eventScroll, 0, maxScroll);
        var end = events.Count - scroll;
        var start = Math.Max(0, end - _maxEvents);
        for (var e = start; e < end; e++)
        {
            var ev = events[e];
            var et = (int)ev.Time;
            var stamp = $"  {(et / 3600).ToString("00", Inv)}:{(et / 60 % 60).ToString("00", Inv)}:{(et % 60).ToString("00", Inv)}  ";
            if (_useColor && ev.Type == SimEventType.Radio)
                sb.Append(Ansi[CCyan]).Append(stamp).Append(ev.Message).Append(Ansi[CDefault]);
            else
                sb.Append(stamp).Append(ev.Message);
            sb.Append('\n');
        }
        if (events.Count == 0) sb.Append("  (none)\n");

        sb.Append("1-99 sel  e engage  m move  h hold  r rtb  p pause  +/- spd  k/l scroll  z/x zoom  wasd pan  f autofit  q quit\n");
        return sb.ToString();
    }
}

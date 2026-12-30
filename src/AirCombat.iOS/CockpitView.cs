using System.Globalization;
using System.Runtime.InteropServices;
using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Frontend.Shared;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The cockpit view (iOS M2 - <c>docs/ios-cockpit-takeover.md</c>): one UIView running the
/// whole app - the menu (seed + airframe pickers, launch), the battle (the canonical tick
/// loop + HUD v1), and the touch actions (menu ops, take/release controls, pause). The
/// rendering mirrors the Windows HUD renderer (<c>AirCombat.Windows/HudRenderer.cs</c> -
/// adopted, not re-derived): the same 1600x900 design space, the same <see cref="GlyphFont"/>,
/// the same layout constants, the same <see cref="HudFrame"/> the shared library builds; the
/// platform primitives are CoreGraphics instead of MonoGame sprites, and the keyboard becomes
/// touch (the plan's M2 scope: direct actions only - flight input, the tilt source, and the
/// weapon buttons land in M3).
///
/// <para><b>The render pump:</b> a <see cref="CADisplayLink"/> drives one callback per display
/// frame - it steps the sim through the shared <see cref="TickLoop"/> (rendering never drives
/// the sim; the fixed 0.1 s steps are the loop's contract) and asks for a redraw; <see
/// cref="Draw(CGRect)"/> is pure layout + pixels. The letterbox maps the design space into
/// whatever landscape rectangle the device offers (UIView's drawing context is y-down - the
/// same orientation the design speaks, so the transform is translate + uniform scale, no
/// flip).</para>
///
/// <para><b>The M1 seam:</b> the take/release button attaches a <see cref="ManualInput"/> to
/// the jet's pilot (the same seam the gamepad rides - <c>CockpitGame.UpdateFlying</c> is the
/// reference). M2 fields it neutral: the taken jet flies straight and level at full throttle
/// until M3's tilt glue writes the channels.</para>
///
/// <para>Honest sensing holds at the pixel level (the Windows renderer's contract, carried
/// over): the scope draws only the frame's contacts (the player's own picture), the warnings
/// only the player's EW state - nothing else reaches the screen.</para>
/// </summary>
public sealed class CockpitView : UIView
{
    private enum State
    {
        Menu,
        Flying,
    }

    // --- The palette: phosphor green for the primary picture, dim green for secondary, the
    // warning colors, and white for the fixed references (the Windows renderer's palette,
    // the same RGB values - the two faces never drift). ---
    private static readonly UIColor Green = UIColor.FromRGB(90, 230, 150);
    private static readonly UIColor Dim = UIColor.FromRGB(45, 130, 90);
    private static readonly UIColor Red = UIColor.FromRGB(255, 70, 70);
    private static readonly UIColor Amber = UIColor.FromRGB(255, 190, 70);
    private static readonly UIColor Friendly = UIColor.FromRGB(90, 170, 255);
    private static readonly UIColor White = UIColor.FromRGB(235, 235, 235);

    // The CGColor caches (the draw path sets colors hundreds of times a frame; the palette is
    // static, so the colors are too). Declaration order matters: the UIColors initialize
    // first (static field initializers run in order).
    private static readonly CGColor CgGreen = Green.CGColor;
    private static readonly CGColor CgDim = Dim.CGColor;
    private static readonly CGColor CgRed = Red.CGColor;
    private static readonly CGColor CgAmber = Amber.CGColor;
    private static readonly CGColor CgFriendly = Friendly.CGColor;
    private static readonly CGColor CgWhite = White.CGColor;

    // The layout constants (the Windows renderer's, byte-identical): the design size is the
    // coordinate space every draw speaks; the letterbox scales it into the device's
    // landscape rectangle.
    private const double DesignWidth = 1600;
    private const double DesignHeight = 900;
    private const double ScreenCenterX = 800;
    private const double ScreenCenterY = 470;
    private const double HorizonPitchPxPerDeg = 3.0;
    private const double HorizonLength = 560;
    private const double HeadingPxPerDeg = 8.0;
    // The tapes speak the display units - feet + knots, the US/NATO cockpit convention
    // (the shared HudUnits): the frame is SI, the conversion rides HudUnits, and the px
    // constants keep the metric tapes' physical span (0.25 px/m -> px/ft, 2 px/m/s -> px/kt).
    private const double AltitudePxPerFt = 0.25 / HudUnits.FeetPerMeter;
    private const double SpeedPxPerKt = 2.0 / HudUnits.KnotsPerMs;
    private const double GunsightPxPerDeg = 10.0;
    private const double ScopeCenterX = 230;
    private const double ScopeCenterY = 700;
    private const double ScopeRadius = 160;

    private const double Scale = 2.0; // the text scale for the primary picture

    // The contact symbols (the Windows renderer's 5x5 glyph sets, same patterns).
    private static readonly string[] DiamondSym = ["..#..", ".#.#.", "#...#", ".#.#.", "..#.."];
    private static readonly string[] CircleSym = [".###.", "#...#", "#...#", "#...#", ".###."];
    private static readonly string[] SquareSym = ["#####", "#...#", "#...#", "#...#", "#####"];
    private static readonly string[] TriangleSym = ["..#..", "..#..", ".###.", ".###.", "#####"];

    // --- The state ------------------------------------------------------------------------

    private readonly TickLoop _ticks = new();
    private readonly MenuState _menu = new();
    private CockpitScenario.Result? _battle;
    private Pilot? _pilot;
    private ManualInput? _manual;
    private HudFrame? _frame;
    private State _state = State.Menu;
    private bool _paused;
    private bool _battleOver;

    // The touch intents: the buttons set the seam request, the frame loop consumes it (the
    // mapper's edge discipline - one consumption per request, wherever the loop runs it).
    private bool _seamRequested;

    // The render clock (the warning blink's time source - display-only, the sim never sees
    // it; accumulated from the display-link deltas so a background freeze doesn't jump it).
    private double _renderClock;

    // The display-link pump.
    private CADisplayLink? _link;
    private double _lastTimestamp;

    public CockpitView(CGRect frame) : base(frame)
    {
        BackgroundColor = UIColor.Black; // the letterbox bars keep the black backing

        // The roster loads once at startup (the data ships in the app bundle - the bundle's
        // analogue of the Windows exe-walk). A missing / broken data tree lands as the menu's
        // error, not a crash (the Windows Initialize pattern).
        try
        {
            _menu.Airframes = CockpitScenario.LoadRoster();
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or InvalidDataException)
        {
            _menu.Error = $"could not load the aircraft data: {ex.Message}";
        }
    }

    // --- The lifecycle + the render pump ----------------------------------------------------

    public override void MovedToWindow()
    {
        base.MovedToWindow();
        if (Window is not null && _link is null)
        {
            _link = CADisplayLink.Create(OnFrame);
            _link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        }
    }

    public override void WillMoveToWindow(UIWindow? window)
    {
        base.WillMoveToWindow(window);
        if (window is null)
        {
            _link?.Invalidate();
            _link = null;
            _lastTimestamp = 0.0;
        }
    }

    private void OnFrame()
    {
        var link = _link;
        if (link is null)
        {
            return;
        }

        var now = link.Timestamp;
        var dt = _lastTimestamp <= 0.0 ? 0.0 : now - _lastTimestamp; // the first frame: no delta yet
        _lastTimestamp = now;

        // A background resume's timestamp jump must not dump a second of sim into one frame
        // (the tick loop's death-spiral guard caps the backlog anyway; the clamp keeps the
        // render clock honest for the warning blink too).
        dt = Math.Min(dt, 0.25);
        _renderClock += dt;

        Update(dt);
        SetNeedsDisplay();
    }

    private void Update(double dt)
    {
        if (_state == State.Flying)
        {
            UpdateFlying(dt);
        }

        // The menu is touch-driven only: the buttons act immediately, nothing to step.
    }

    // --- The battle -------------------------------------------------------------------------

    private void UpdateFlying(double dt)
    {
        if (_battle is not { } battle)
        {
            _state = State.Menu;
            return;
        }

        var sim = battle.Sim;
        var jet = battle.PlayerJet;

        // The M1 seam's two directions (the touch button's request): attach Manual to take
        // the stick, null to release it back to the AI - the same seam the gamepad rides
        // (CockpitGame.UpdateFlying is the reference). M2 fields the seam neutral: the taken
        // jet flies straight and level at full throttle until M3's tilt glue writes the
        // channels.
        if (_seamRequested)
        {
            _seamRequested = false;
            if (_pilot is { } pilot)
            {
                if (pilot.Manual is null)
                {
                    if (jet.Alive && !jet.Landed)
                    {
                        pilot.Manual = _manual; // take the stick - the AI path steps aside
                    }
                }
                else
                {
                    pilot.Manual = null; // release - the AI adopts the jet again
                }
            }
        }

        if (_paused || _battleOver)
        {
            return; // the battle holds; the frame keeps rendering
        }

        // The canonical tick loop: fixed 0.1 s steps from the display-link accumulator.
        // M2 has no weapon buttons (M3): the gun/missile channels stay silent; the sim
        // ticks untouched otherwise.
        var steps = _ticks.Advance(dt);
        for (var i = 0; i < steps; i++)
        {
            sim.Tick(TickLoop.StepSeconds);
            if (sim.Result is not null)
            {
                _battleOver = true;
                break;
            }
        }

        _frame = HudModel.Build(jet, sim);
    }

    private void Launch()
    {
        try
        {
            _battle = CockpitScenario.Build(_menu.SelectedAirframe, _menu.Seed);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or InvalidDataException or ArgumentException)
        {
            _menu.Error = $"could not build the battle: {ex.Message}";
            _menu.Airframes = Array.Empty<string>(); // back to a broken menu, not a crash
            return;
        }

        _pilot = _battle.Sim.GetPilot(_battle.PlayerJet.Id);
        _manual = new ManualInput(); // neutral: full throttle, no commands (M3's tilt glue writes the channels)
        _ticks.Reset();
        _seamRequested = false;
        _paused = false;
        _battleOver = false;
        _frame = null;
        _state = State.Flying;
    }

    private void ReturnToMenu()
    {
        _battle = null;
        _pilot = null;
        _manual = null;
        _frame = null;
        _seamRequested = false;
        _paused = false;
        _battleOver = false;
        _state = State.Menu;
    }

    // --- The touch ----------------------------------------------------------------------------

    /// <summary>
    /// One touch button in the design space: the rect, the label, the label's scale, and the
    /// action the tap runs. The buttons are computed per frame (<see cref="ActiveButtons"/>),
    /// so the labels always reflect the live state (the take/release button flips with the
    /// seam).
    /// </summary>
    private readonly record struct TouchButton(CGRect Rect, string Label, double LabelScale, Action Action);

    private IReadOnlyList<TouchButton> ActiveButtons()
    {
        var buttons = new List<TouchButton>(3);

        if (_state == State.Menu)
        {
            if (_menu.CanLaunch)
            {
                // The seed row: +/-1 taps (the Windows menu's Left/Right parity) + RANDOM
                // (the R parity - the practical path for an 8-digit seed).
                buttons.Add(new TouchButton(new CGRect(500, 395, 70, 56), "<", Scale, () => _menu.AdjustSeed(-1)));
                buttons.Add(new TouchButton(new CGRect(1030, 395, 70, 56), ">", Scale, () => _menu.AdjustSeed(1)));
                buttons.Add(new TouchButton(new CGRect(1130, 395, 250, 56), "RANDOM", Scale, () => _menu.RandomizeSeed()));

                // The airframe row: the roster cycles with wrap (the Up/Down parity).
                buttons.Add(new TouchButton(new CGRect(320, 485, 70, 56), "<", Scale, () => _menu.CycleAirframe(-1)));
                buttons.Add(new TouchButton(new CGRect(1210, 485, 70, 56), ">", Scale, () => _menu.CycleAirframe(1)));

                buttons.Add(new TouchButton(new CGRect(550, 620, 500, 90), "LAUNCH BATTLE", 3.0, Launch));
            }

            return buttons;
        }

        if (_battleOver)
        {
            buttons.Add(new TouchButton(new CGRect(600, 430, 400, 70), "BACK TO MENU", Scale, ReturnToMenu));
            return buttons;
        }

        // In flight: the seam button (right thumb's zone - clear of the scope, the ticker,
        // and the stores panel) + the pause button. The battle-over overlay replaces both.
        var isManual = _pilot?.Manual is not null;
        buttons.Add(new TouchButton(new CGRect(1180, 776, 400, 52), isManual ? "RELEASE CONTROLS" : "TAKE CONTROLS", Scale, () => _seamRequested = true));
        buttons.Add(new TouchButton(new CGRect(1180, 836, 400, 52), _paused ? "RESUME" : "PAUSE", Scale, () => _paused = !_paused));
        return buttons;
    }

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);

        // Hit-test in the design space: the touch point maps back through the same letterbox
        // transform the draw uses (the view's bounds are the same at touch time as at draw
        // time - a rotation re-lays the view out before the next touch).
        var (scale, offsetX, offsetY) = Layout();
        foreach (var touch in touches.Cast<UITouch>())
        {
            var point = touch.LocationInView(this);
            var dx = (point.X - offsetX) / scale;
            var dy = (point.Y - offsetY) / scale;

            foreach (var button in ActiveButtons())
            {
                var r = button.Rect;
                if (dx >= r.X && dx < r.X + r.Width && dy >= r.Y && dy < r.Y + r.Height)
                {
                    button.Action();
                    break; // one button per touch (the buttons never overlap)
                }
            }
        }
    }

    /// <summary>
    /// The letterbox: the design space's uniform scale + centering offsets within the view's
    /// bounds (the bars keep the view's black background). A degenerate view (zero size,
    /// pre-layout) falls back to 1:1 rather than divide by zero.
    /// </summary>
    private (double Scale, double OffsetX, double OffsetY) Layout()
    {
        var bounds = Bounds;
        var scale = Math.Min(bounds.Width / DesignWidth, bounds.Height / DesignHeight);
        if (scale <= 0.0 || double.IsNaN(scale))
        {
            scale = 1.0;
        }

        return (scale, (bounds.Width - DesignWidth * scale) / 2.0, (bounds.Height - DesignHeight * scale) / 2.0);
    }

    // --- The draw ------------------------------------------------------------------------------

    public override void Draw(CGRect rect)
    {
        base.Draw(rect);

        using var context = UIGraphics.GetCurrentContext();
        if (context is null)
        {
            return;
        }

        var (scale, offsetX, offsetY) = Layout();

        // The letterbox transform: translate + uniform scale. UIView's drawing context is
        // y-down (the docs' contract: origin top-left, +y down) - the same orientation the
        // design space and GlyphFont's rows speak, so no flip is needed (the image/PDF flip
        // is for asset drawing, not path drawing).
        context.SaveState();
        context.TranslateCTM((NFloat)offsetX, (NFloat)offsetY);
        context.ScaleCTM((NFloat)scale, (NFloat)scale);
        context.ClipToRect(new CGRect(0, 0, DesignWidth, DesignHeight)); // the design rect is the canvas

        switch (_state)
        {
            case State.Menu:
                DrawMenu(context);
                break;
            case State.Flying:
                if (_frame is { } frame)
                {
                    DrawHud(context, frame);
                }

                break;
        }

        context.RestoreState();
    }

    // --- The menu --------------------------------------------------------------------------------

    private void DrawMenu(CGContext context)
    {
        TextCenter(context, "AIRCOMBAT", ScreenCenterX, 170, 6.0, CgGreen);
        TextCenter(context, "IOS COCKPIT - M2", ScreenCenterX, 260, 2.0, CgDim);

        if (_menu.Error is { } error)
        {
            TextCenter(context, "ERROR : " + Trunc(error, 90), ScreenCenterX, 700, 2.0, CgRed);
            return; // the broken menu shows the error; the buttons are gone with it
        }

        TextCenter(context, $"SEED  {_menu.Seed}", ScreenCenterX, 408, Scale, CgGreen);

        var airframe = Trunc(_menu.SelectedAirframe, 26);
        var counter = _menu.Airframes.Count == 0 ? "" : $"   {_menu.AirframeIndex + 1} / {_menu.Airframes.Count}";
        TextCenter(context, $"AIRFRAME  {airframe}{counter}", ScreenCenterX, 498, Scale, CgGreen);

        TextCenter(context, "M2 SKELETON : TOUCH ACTIONS ONLY - M3 ADDS TILT STEERING + WEAPON TOUCH", ScreenCenterX, 760, 1.0, CgDim);

        DrawButtons(context);
    }

    // --- The HUD -----------------------------------------------------------------------------------

    private void DrawHud(CGContext context, HudFrame frame)
    {
        DrawTitle(context);
        DrawStatus(context, frame);
        DrawHeadingTape(context, frame);
        DrawAltitudeTape(context, frame);
        DrawSpeedTape(context, frame);
        DrawHorizon(context, frame);
        DrawGunsight(context, frame);
        DrawScope(context, frame);
        DrawStores(context, frame);
        DrawWarnings(context, frame);
        DrawTicker(context, frame);
        DrawButtons(context);

        if (_paused)
        {
            TextCenter(context, "PAUSED", ScreenCenterX, 380, 4.0, CgWhite);
            TextCenter(context, "TAP RESUME", ScreenCenterX, 450, Scale, CgDim);
        }

        if (_battleOver && frame.BattleResult is { } result)
        {
            TextCenter(context, result.ToUpperInvariant(), ScreenCenterX, 300, 4.0, CgGreen);
        }
    }

    private static void DrawTitle(CGContext context) =>
        Text(context, "AIRCOMBAT : MODERN (IOS)", 30, 24, Scale, CgDim);

    private static void DrawStatus(CGContext context, HudFrame frame)
    {
        const double right = 1570;
        TextRight(context, $"T+{frame.BattleTime.ToString("F1", CultureInfo.InvariantCulture)}S   SEED {frame.Seed}", right, 24, Scale, CgGreen);
        TextRight(context, frame.Callsign + "   " + Trunc(frame.Airframe, 18), right, 52, Scale, CgGreen);
        var mode = frame.IsManual ? "MANUAL" : "AI";
        var selected = SelectedLabel(frame);
        TextRight(context, selected is null ? mode : $"{mode}   SEL : {selected}", right, 80, Scale, frame.IsManual ? CgGreen : CgDim);
    }

    private static string? SelectedLabel(HudFrame frame)
    {
        foreach (var c in frame.Contacts)
        {
            if (c.IsSelected)
            {
                return Trunc(c.Label, 16);
            }
        }

        return null;
    }

    private static void DrawHeadingTape(CGContext context, HudFrame frame)
    {
        const double centerY = 64;
        const double halfWidth = 240; // +/-30 degrees at 8 px/deg

        Line(context, ScreenCenterX, centerY, halfWidth * 2, 2, 0.0, CgDim);

        foreach (var tick in HudMath.TapeTicks(frame.HeadingDeg, 30, 5))
        {
            var delta = HudMath.CompassDeltaDeg(frame.HeadingDeg, tick);
            var x = ScreenCenterX + Math.Round(delta * HeadingPxPerDeg);
            if (Math.Abs(x - ScreenCenterX) > halfWidth)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 10) == 0;
            var height = major ? 14 : 8;
            Line(context, x, centerY + height / 2 + 1, 2, height, 0.0, CgDim); // a vertical tick: width 2, height h
            if (major)
            {
                var label = ((int)tick % 360 + 360) % 360;
                TextCenter(context, label.ToString("D3", CultureInfo.InvariantCulture), x, centerY + 18, 1.0, CgGreen);
            }
        }

        // The current heading, boxed at the tape's center.
        var heading = (int)Math.Round(frame.HeadingDeg) % 360;
        var text = heading.ToString("D3", CultureInfo.InvariantCulture);
        var width = GlyphFont.TextWidth(text, 2.0);
        Box(context, ScreenCenterX - width / 2 - 6, 28, width + 12, 24, CgGreen);
        TextCenter(context, text, ScreenCenterX, 33, 2.0, CgGreen);
    }

    private static void DrawAltitudeTape(CGContext context, HudFrame frame)
    {
        const double lineX = 230;
        const double centerY = 450;
        const double halfHeight = 250; // +/-3280 ft at ~0.076 px/ft - the metric tape's span

        Line(context, lineX, centerY, 2, halfHeight * 2, 0.0, CgDim); // the tape's vertical line (width 2, the span tall)

        var altitudeFt = HudUnits.Feet(frame.AltitudeM);
        foreach (var tick in HudMath.TapeTicks(altitudeFt, halfHeight / AltitudePxPerFt, 200))
        {
            var y = centerY + Math.Round((altitudeFt - tick) * AltitudePxPerFt);
            if (Math.Abs(y - centerY) > halfHeight)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 1000) == 0;
            var length = major ? 14 : 8;
            Line(context, lineX - length / 2 - 1, y, length, 2, 0.0, CgDim);
            if (major)
            {
                Text(context, tick.ToString("F0", CultureInfo.InvariantCulture), lineX - length - 46, y - 7, 1.0, CgGreen);
            }
        }

        var altitude = ((int)HudUnits.AltitudeReadoutFt(frame.AltitudeM)).ToString(CultureInfo.InvariantCulture);
        Box(context, 150, centerY - 12, 74, 24, CgGreen);
        Text(context, altitude, 156, centerY - 7, 2.0, CgGreen);
    }

    private static void DrawSpeedTape(CGContext context, HudFrame frame)
    {
        const double lineX = 1370;
        const double centerY = 450;
        const double halfHeight = 250; // +/-243 kt at ~1.03 px/kt - the metric tape's span

        Line(context, lineX, centerY, 2, halfHeight * 2, 0.0, CgDim); // the tape's vertical line (width 2, the span tall)

        var speedKts = HudUnits.Knots(frame.SpeedMs);
        foreach (var tick in HudMath.TapeTicks(speedKts, halfHeight / SpeedPxPerKt, 20))
        {
            var y = centerY + Math.Round((speedKts - tick) * SpeedPxPerKt);
            if (Math.Abs(y - centerY) > halfHeight)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 100) == 0;
            var length = major ? 14 : 8;
            Line(context, lineX + length / 2 + 1, y, length, 2, 0.0, CgDim);
            if (major && tick >= 0)
            {
                Text(context, tick.ToString("F0", CultureInfo.InvariantCulture), lineX + length + 6, y - 7, 1.0, CgGreen);
            }
        }

        var speed = ((int)HudUnits.SpeedReadoutKts(frame.SpeedMs)).ToString(CultureInfo.InvariantCulture);
        Box(context, 1382, centerY - 12, 62, 24, CgGreen);
        Text(context, speed, 1388, centerY - 7, 2.0, CgGreen);
    }

    private static void DrawHorizon(CGContext context, HudFrame frame)
    {
        // The horizon line: pitch offsets it vertically (nose up pushes it down the screen),
        // roll rotates it about the screen center (right wing down -> the line rotates
        // counter-clockwise, so the screen rotation is -roll). The rotation convention matches
        // the Windows renderer's (screen-clockwise-positive; UIKit's y-down context gives
        // RotateCTM the same sense as XNA's screen rotation).
        var offsetY = Math.Round(frame.PitchDeg * HorizonPitchPxPerDeg);
        var rollRad = -frame.RollDeg * HudMath.RadPerDeg;
        Line(context, ScreenCenterX, ScreenCenterY + offsetY, HorizonLength, 3, rollRad, CgGreen);

        // The fixed reference at the screen center (the aircraft's own mark).
        Rect(context, ScreenCenterX - 22, ScreenCenterY - 1, 44, 3, CgWhite);
        Rect(context, ScreenCenterX - 1, ScreenCenterY - 4, 3, 9, CgWhite);

        TextCenter(context,
            $"PTCH {frame.PitchDeg.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)}   ROLL {frame.RollDeg.ToString("+000;-000;000", CultureInfo.InvariantCulture)}",
            ScreenCenterX, ScreenCenterY + 130, 1.0, CgDim);
    }

    private static void DrawGunsight(CGContext context, HudFrame frame)
    {
        // The reticle: a small ring, a center dot, and the four ticks.
        Circle(context, ScreenCenterX, ScreenCenterY, 22, CgDim);
        Rect(context, ScreenCenterX - 1, ScreenCenterY - 1, 3, 3, CgGreen);
        Line(context, ScreenCenterX, ScreenCenterY - 30, 2, 8, 0.0, CgDim);
        Line(context, ScreenCenterX, ScreenCenterY + 30, 2, 8, 0.0, CgDim);
        Line(context, ScreenCenterX - 30, ScreenCenterY, 8, 2, 0.0, CgDim);
        Line(context, ScreenCenterX + 30, ScreenCenterY, 8, 2, 0.0, CgDim);

        // The selected track's pip: its bearing / elevation off the boresight, clamped to the
        // gunsight's field (a clamped pip draws dim - the target is off the sight).
        foreach (var c in frame.Contacts)
        {
            if (!c.IsSelected)
            {
                continue;
            }

            var px = ScreenCenterX + Math.Round(Math.Clamp(c.RelativeBearingDeg * GunsightPxPerDeg, -260, 260));
            var py = ScreenCenterY - Math.Round(Math.Clamp(c.ElevationDeg * GunsightPxPerDeg, -200, 200));
            var clamped = Math.Abs(c.RelativeBearingDeg) > 26 || Math.Abs(c.ElevationDeg) > 20;
            var color = clamped ? CgDim : CgGreen;

            Rect(context, px - 5, py - 5, 11, 2, color);
            Rect(context, px - 5, py + 4, 11, 2, color);
            Rect(context, px - 5, py - 5, 2, 11, color);
            Rect(context, px + 4, py - 5, 2, 11, color);
            Text(context, $"{(c.RangeM / 1000.0).ToString("F1", CultureInfo.InvariantCulture)}KM", px + 14, py - 7, 1.0, color);
        }
    }

    private static void DrawScope(CGContext context, HudFrame frame)
    {
        // The rings, the crosshair, and the own-ship mark.
        Circle(context, ScopeCenterX, ScopeCenterY, ScopeRadius, CgDim);
        Circle(context, ScopeCenterX, ScopeCenterY, ScopeRadius * 2 / 3, CgDim);
        Circle(context, ScopeCenterX, ScopeCenterY, ScopeRadius / 3, CgDim);
        Line(context, ScopeCenterX, ScopeCenterY, ScopeRadius * 2, 1, 0.0, CgDim); // the horizontal crosshair
        Line(context, ScopeCenterX, ScopeCenterY, 1, ScopeRadius * 2, 0.0, CgDim); // the vertical one
        Symbol(context, TriangleSym, ScopeCenterX, ScopeCenterY, CgGreen, 2); // own ship, nose up

        // The contacts - the honest picture only, heading-up (the frame's scope positions).
        foreach (var c in frame.Contacts)
        {
            var x = ScopeCenterX + Math.Round(c.Scope.X * ScopeRadius);
            var y = ScopeCenterY + Math.Round(c.Scope.Y * ScopeRadius);
            var color = ScopeColor(c);
            Symbol(context, ScopeSymbol(c.Identification), x, y, color, 2);

            if (c.IsSelected)
            {
                Bracket(context, x, y, CgWhite); // the selection brackets
            }

            if (c.Scope.Out)
            {
                // Beyond the current range: a tick pointing out of the ring, along the
                // contact's scope direction (the screen angle of its normalized position).
                var nx = Math.Round(c.Scope.X * (ScopeRadius + 8));
                var ny = Math.Round(c.Scope.Y * (ScopeRadius + 8));
                Line(context, x + nx / 2, y + ny / 2, 8, 2, Math.Atan2(c.Scope.Y, c.Scope.X), color);
            }
        }

        var rangeKm = frame.ScopeRangeM / 1000.0;
        Text(context, $"RNG {rangeKm.ToString("F0", CultureInfo.InvariantCulture)}KM   N {frame.Contacts.Count}", ScopeCenterX - 100, ScopeCenterY + ScopeRadius + 14, 1.0, CgDim);
        var selected = SelectedLabel(frame);
        if (selected is not null)
        {
            Text(context, $"SEL : {selected}", ScopeCenterX - 100, ScopeCenterY + ScopeRadius + 30, 1.0, CgGreen);
        }
    }

    private static CGColor ScopeColor(HudContactFrame c) => c.Identification switch
    {
        Identification.Hostile => CgRed,
        Identification.Friendly => CgFriendly,
        Identification.Unknown => CgAmber,
        _ => CgWhite, // Neutral
    };

    private static string[] ScopeSymbol(Identification identification) => identification switch
    {
        Identification.Hostile => DiamondSym,
        Identification.Friendly => CircleSym,
        Identification.Unknown => SquareSym,
        _ => TriangleSym, // Neutral
    };

    private static void DrawStores(CGContext context, HudFrame frame)
    {
        const double x = 1250;
        var y = 560.0;
        const double step = 24;

        // Fuel: the percent + a bar that reddens as the tank empties.
        var fuelPct = frame.FuelFraction * 100.0;
        Text(context, $"FUEL {fuelPct.ToString("F0", CultureInfo.InvariantCulture)}%", x, y, Scale, CgGreen);
        var barX = x + 150;
        Rect(context, barX, y + 4, 124, 14, CgDim);
        var fill = Math.Round(120 * frame.FuelFraction);
        var fuelColor = frame.FuelFraction > 0.5 ? CgGreen : frame.FuelFraction > 0.2 ? CgAmber : CgRed;
        if (fill > 0)
        {
            Rect(context, barX + 2, y + 6, fill, 10, fuelColor);
        }

        y += step;
        Text(context, $"GUN {frame.GunAmmo}", x, y, Scale, CgGreen);
        y += step;
        Text(context, $"FLR {frame.Flares}   CHD {frame.Chaff}", x, y, Scale, CgGreen);
        y += step;
        Text(context, $"INTG {(frame.Integrity * 100.0).ToString("F0", CultureInfo.InvariantCulture)}%", x, y, Scale, frame.Integrity > 0.5 ? CgGreen : CgAmber);
        y += step;

        // The carried racks (the frame's stores - spent racks are already dropped).
        var shown = Math.Min(frame.Stores.Count, 4);
        for (var i = 0; i < shown; i++)
        {
            var store = frame.Stores[i];
            var fox = store.FoxNumber > 0 ? $" ({store.FoxNumber})" : "";
            Text(context, $"{Trunc(store.Name, 14)}  X{store.Count}{fox}", x, y, Scale, CgGreen);
            y += step;
        }

        if (frame.Stores.Count > shown)
        {
            Text(context, $"+{frame.Stores.Count - shown} MORE", x, y, Scale, CgDim);
        }
    }

    private void DrawWarnings(CGContext context, HudFrame frame)
    {
        // The lamps blink at 2 Hz while active (the render clock - display-only, the sim never
        // sees it); dim green while quiet. The MAW lamp carries the inbound bearing when the
        // suite has an estimate (the warning points the way the threat is).
        var blink = (int)(_renderClock * 2) % 2 == 0;
        const double x = 30;
        var y = 60.0;
        const double step = 30;

        Text(context, "RWR", x, y, Scale, frame.Warnings.Rwr && blink ? CgRed : CgDim);
        y += step;
        var mawText = frame.Warnings.InboundBearingDeg is { } bearing
            ? $"MAW {bearing.ToString("+0;-0;0", CultureInfo.InvariantCulture)}"
            : "MAW";
        Text(context, mawText, x, y, Scale, frame.Warnings.InboundMissile && blink ? CgRed : CgDim);
        y += step;
        Text(context, "GND", x, y, Scale, frame.Warnings.GroundRwr && blink ? CgAmber : CgDim);
    }

    private static void DrawTicker(CGContext context, HudFrame frame)
    {
        // The battle's most recent events, oldest first (the newest at the bottom), colored by
        // kind - the same feed the Windows renderer colors (the event->cue contract's read
        // side; M4 adds the audio).
        const double x = 430;
        const double bottom = 880;
        const double lineHeight = 18;
        var lines = Math.Min(frame.Ticker.Count, 4);
        for (var i = 0; i < lines; i++)
        {
            var line = frame.Ticker[frame.Ticker.Count - 1 - i]; // newest last in the frame -> drawn bottom-up
            var color = line.Type switch
            {
                SimEventType.Kill or SimEventType.Crash or SimEventType.Wipeout or SimEventType.Sunk or SimEventType.Fuel => CgRed,
                SimEventType.Launch or SimEventType.Hit or SimEventType.Miss or SimEventType.Decoy => CgAmber,
                _ => CgDim,
            };
            var text = Trunc($"T+{line.Time.ToString("F1", CultureInfo.InvariantCulture)} {line.Message.ToUpperInvariant()}", 115);
            Text(context, text, x, bottom - (i + 1) * lineHeight, 1.0, color);
        }
    }

    private void DrawButtons(CGContext context)
    {
        foreach (var button in ActiveButtons())
        {
            var r = button.Rect;
            Box(context, r.X, r.Y, r.Width, r.Height, CgGreen);
            TextCenter(context, button.Label, r.X + r.Width / 2, r.Y + (r.Height - 7 * button.LabelScale) / 2, button.LabelScale, CgGreen);
        }
    }

    // --- The primitives (the Windows renderer's set, CoreGraphics ink) ------------------------------

    private static void Text(CGContext context, string s, double x, double y, double scale, CGColor color)
    {
        context.SetFillColor(color);
        var px = x;
        foreach (var ch in s)
        {
            var rows = GlyphFont.Rows(ch);
            if (rows is not null)
            {
                for (var r = 0; r < rows.Length; r++)
                {
                    var row = rows[r];
                    for (var c = 0; c < row.Length; c++)
                    {
                        if (row[c] == '#')
                        {
                            context.FillRect(new CGRect(px + c * scale, y + r * scale, scale, scale));
                        }
                    }
                }
            }

            px += GlyphFont.Advance * scale;
        }
    }

    private static void TextRight(CGContext context, string s, double rightX, double y, double scale, CGColor color) =>
        Text(context, s, rightX - GlyphFont.TextWidth(s, scale), y, scale, color);

    private static void TextCenter(CGContext context, string s, double centerX, double y, double scale, CGColor color) =>
        Text(context, s, centerX - GlyphFont.TextWidth(s, scale) / 2, y, scale, color);

    private static void Rect(CGContext context, double x, double y, double width, double height, CGColor color)
    {
        context.SetFillColor(color);
        context.FillRect(new CGRect(x, y, width, height));
    }

    private static void Box(CGContext context, double x, double y, double width, double height, CGColor color)
    {
        Rect(context, x, y, width, 2, color);
        Rect(context, x, y + height - 2, width, 2, color);
        Rect(context, x, y, 2, height, color);
        Rect(context, x + width - 2, y, 2, height, color);
    }

    /// <summary>A line centered at (<paramref name="cx"/>, <paramref name="cy"/>) with the given
    /// length, thickness, and rotation (radians, clockwise-positive - the screen convention,
    /// the same sense as the Windows renderer's: UIKit's y-down context makes RotateCTM's
    /// positive angle read clockwise on screen, matching XNA's screen rotation).</summary>
    private static void Line(CGContext context, double cx, double cy, double length, double thickness, double rotationRad, CGColor color)
    {
        context.SaveState();
        context.TranslateCTM((NFloat)cx, (NFloat)cy);
        if (rotationRad != 0.0)
        {
            context.RotateCTM((NFloat)rotationRad);
        }

        context.SetFillColor(color);
        context.FillRect(new CGRect(-length / 2, -thickness / 2, length, thickness));
        context.RestoreState();
    }

    private static void Circle(CGContext context, double cx, double cy, double radius, CGColor color)
    {
        // A true stroked arc: the Windows renderer's dotted circle is its pixel-drawing path's
        // artifact; the geometry (center + radius) is the same, the ink is cleaner.
        context.SetStrokeColor(color);
        context.SetLineWidth(2);
        context.BeginPath();
        context.AddArc((NFloat)cx, (NFloat)cy, (NFloat)radius, 0, (NFloat)(2.0 * Math.PI), false);
        context.StrokePath();
    }

    /// <summary>A 5x5 glyph symbol centered at (<paramref name="cx"/>, <paramref name="cy"/>).</summary>
    private static void Symbol(CGContext context, string[] pattern, double cx, double cy, CGColor color, int scale)
    {
        var size = pattern.Length * scale;
        var left = cx - size / 2.0;
        var top = cy - size / 2.0;
        for (var r = 0; r < pattern.Length; r++)
        {
            var row = pattern[r];
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] == '#')
                {
                    Rect(context, left + c * scale, top + r * scale, scale, scale, color);
                }
            }
        }
    }

    /// <summary>The four corner brackets around a scope contact (the selection).</summary>
    private static void Bracket(CGContext context, double cx, double cy, CGColor color)
    {
        const double half = 9;
        const double arm = 4;
        Rect(context, cx - half, cy - half, arm, 2, color);
        Rect(context, cx - half, cy - half, 2, arm, color);
        Rect(context, cx + half - arm, cy - half, arm, 2, color);
        Rect(context, cx + half - 2, cy - half, 2, arm, color);
        Rect(context, cx - half, cy + half - 2, arm, 2, color);
        Rect(context, cx - half, cy + half - arm, 2, arm, color);
        Rect(context, cx + half - arm, cy + half - 2, arm, 2, color);
        Rect(context, cx + half - 2, cy + half - arm, 2, arm, color);
    }

    private static string Trunc(string s, int maxChars) =>
        s.Length <= maxChars ? s : s[..(maxChars - 1)] + ">";
}
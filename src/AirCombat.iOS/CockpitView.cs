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
/// The cockpit view (iOS M2+M3 - <c>docs/ios-cockpit-takeover.md</c>): one UIView running the
/// whole app - the menu (seed + airframe pickers, launch), the battle (the canonical tick
/// loop + HUD v1 + the flight controls), and the touch actions (menu ops, take/release
/// controls, pause). The rendering mirrors the Windows HUD renderer
/// (<c>AirCombat.Windows/HudRenderer.cs</c> - adopted, not re-derived): the same 1600x900
/// design space, the same <see cref="GlyphFont"/>, the same layout constants, the same
/// <see cref="HudFrame"/> the shared library builds; the platform primitives are CoreGraphics
/// instead of MonoGame sprites, and the keyboard becomes touch.
///
/// <para><b>The render pump:</b> a <see cref="CADisplayLink"/> drives one callback per display
/// frame - it steps the sim through the shared <see cref="TickLoop"/> (rendering never drives
/// the sim; the fixed 0.1 s steps are the loop's contract) and asks for a redraw; <see
/// cref="Draw(CGRect)"/> is pure layout + pixels. The letterbox maps the design space into
/// whatever landscape rectangle the device offers (UIView's drawing context is y-down - the
/// same orientation the design speaks, so the transform is translate + uniform scale, no
/// flip).</para>
///
/// <para><b>The M1 seam + the flight input (M3):</b> the take/release button attaches the
/// shared <see cref="InputMapper"/>'s <see cref="ManualInput"/> to the jet's pilot (the same
/// seam the gamepad rides - <c>CockpitGame.UpdateFlying</c> is the pump's reference). The
/// mapper's sample is filled every frame from two sources on the same slots: the CoreMotion
/// tilt (<see cref="MotionInput"/> - the phone as a stick, CAL to set the neutral pose) and
/// the on-screen stick (the fallback the simulator flies on; it overrides the tilt while its
/// touch claims the slots). The weapon row (Fox 1/2/3, gun hold, target cycle, countermeasures,
/// afterburner toggle) rides the same seam: the holds through the mapper's sample, the presses
/// straight onto <c>Pilot.QueueCommand</c> at touch time (the keyboard path's parity -
/// <c>Pilot.QueueCommand</c> is a no-op on an AI-driven jet). Every command lands in the
/// battle's input log, so the session replays.</para>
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

    // The flight controls' geometry (M3). The stick's ring sits over the scope by design - the
    // left thumb rests bottom-left, and the rings stay thin/dim so the picture shows through
    // (the scope is a display, not a control; nothing it draws is hidden by the ring). The
    // weapon row spans the free band above the ticker (under the gunsight's pip field, clear
    // of the scope and the stores panel); CAL tucks into the bottom-left corner, clear of the
    // ring but inside the stick's hit zone (the routing checks CAL first).
    private const double StickCenterX = 230;
    private const double StickCenterY = 752;
    private const double StickRadius = 112; // the ring's radius = the vector's full scale
    private const double StickZoneHalf = 150; // the hit zone: a generous square around the ring
    private const double KnobRadius = 14;
    private const double WeaponRowX = 405;
    private const double WeaponRowY = 706;
    private const double WeaponBtnW = 96;
    private const double WeaponBtnGap = 12;
    private const double WeaponRowH = 52;
    private const double CalX = 32;
    private const double CalY = 816;
    private const double CalW = 100;
    private const double CalH = 48;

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
    private HudFrame? _frame;
    private State _state = State.Menu;
    private bool _paused;
    private bool _battleOver;

    // --- The flight input stack (M3) -----------------------------------------------------------------
    // The tilt source end-to-end (CoreMotion -> the shared TiltSource -> the stick slots), the
    // shared mapper over the iOS touch profile, and the reused sample (no per-frame allocation -
    // the sample's contract: fill it once per frame, the mapper reads, never writes).
    private readonly MotionInput _motion = new();
    private readonly InputMapper _mapper = new(IosBindings.Create());
    private readonly InputSample _sample = new();

    // The touch-state machine: the stick's claiming touch + its normalized vector (y-up: stick
    // up = +1 = climb, the glue flips the screen's y-down), the gun's hold touch + held state,
    // the afterburner toggle. A touch's identity is its reference (a UITouch lives through its
    // began/moved/ended phases; a new touch is a new object) - the same pattern UIKit's own
    // gesture recognizers ride.
    private UITouch? _stickTouch;
    private double _stickX;
    private double _stickY;
    private UITouch? _gunTouch;
    private bool _gunHeld;
    private bool _afterburnerOn;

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
            _motion.Start(); // the tilt stream rides the window (a no-op on the simulator)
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
            _motion.Stop();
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
        var pilot = _pilot;

        // The frame's sample (M3): self-heal a background suspend, then fill it - the tilt
        // source writes its two slots (when a live attitude exists), the on-screen stick
        // overrides them while its touch claims the zone (the fallback source the simulator
        // flies on), and the afterburner toggle + the gun hold ride their slots (the
        // profile's hold actions). The sample is reused across frames - Clear, fill, read.
        _motion.EnsureRunning();
        var sample = _sample;
        sample.Clear();
        _motion.FillSample(sample);
        if (_stickTouch is not null)
        {
            sample[ControlSlot.LeftStickX] = _stickX;
            sample[ControlSlot.LeftStickY] = _stickY;
        }

        sample[ControlSlot.ButtonA] = _afterburnerOn ? 1.0 : 0.0;
        sample[ControlSlot.ButtonB] = _gunHeld ? 1.0 : 0.0;

        // The shared mapper shapes the frame (the axes smooth toward the sample, the holds
        // read, the edges compute). It runs every frame, pause included - exactly as the
        // Windows pump's (the axes glide while frozen; the edges simply die unused).
        _mapper.Update(sample, dt);

        // The M1 seam's two directions (the touch button's request): attach the mapper's
        // Manual to take the stick, null to release it back to the AI - the same seam the
        // gamepad rides (CockpitGame.UpdateFlying is the reference).
        if (_seamRequested)
        {
            _seamRequested = false;
            if (pilot is not null)
            {
                if (pilot.Manual is null)
                {
                    if (jet.Alive && !jet.Landed)
                    {
                        pilot.Manual = _mapper.Manual; // take the stick - the AI path steps aside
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

        // The discrete commands: the mapper's press edges (empty on the iOS profile - the
        // Fox / cycle / CM presses queue straight onto the pilot at touch time, the keyboard
        // path's parity) and the gun - a held trigger: one FireGun per tick it stays held
        // (the M1 discipline, the Windows pump's pattern; the gun's rate accumulator meters
        // the rounds, so a burst is a burst of ticks, not of clicks).
        var gunHeld = false;
        if (pilot?.Manual is not null)
        {
            foreach (var command in _mapper.CommandEdges)
            {
                pilot.QueueCommand(command);
            }

            gunHeld = _mapper.GunHeld;
        }

        // The canonical tick loop: fixed 0.1 s steps from the display-link accumulator.
        var steps = _ticks.Advance(dt);
        for (var i = 0; i < steps; i++)
        {
            if (gunHeld && pilot is not null)
            {
                pilot.QueueCommand(ManualCommandKind.FireGun);
            }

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
        _mapper.Reset(); // fresh axes / throttle / edges for the new battle
        ResetFlightTouch();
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
        _frame = null;
        _seamRequested = false;
        _paused = false;
        _battleOver = false;
        ResetFlightTouch();
        _state = State.Menu;
    }

    /// <summary>Clears the flight touch-state machine (a new battle starts hands-off: the
    /// stick unclaimed, the gun cold, the afterburner off). The tilt calibration deliberately
    /// survives - the pilot's neutral pose is a device property, not a battle one.</summary>
    private void ResetFlightTouch()
    {
        _stickTouch = null;
        _stickX = 0.0;
        _stickY = 0.0;
        _gunTouch = null;
        _gunHeld = false;
        _afterburnerOn = false;
    }

    // --- The touch ----------------------------------------------------------------------------

    /// <summary>
    /// One touch button in the design space: the rect, the label, the label's scale, and the
    /// action the tap runs. The buttons are computed per frame (<see cref="ActiveButtons"/>),
    /// so the labels always reflect the live state (the take/release button flips with the
    /// seam).
    /// </summary>
    private readonly record struct TouchButton(CGRect Rect, string Label, double LabelScale, Action Action);

    /// <summary>One flight-control button (M3): the weapon row's boxes. Unlike a
    /// <see cref="TouchButton"/>, these are stateful (the gun holds, the afterburner toggles)
    /// or queue straight onto the pilot's seam (the presses) - the routing below owns them, not
    /// the immediate-action button pass.</summary>
    private enum FlightButtonKind
    {
        Afterburner,
        LaunchIr,
        LaunchSarh,
        LaunchArh,
        Gun,
        CycleTarget,
        Countermeasures,
    }

    private readonly record struct FlightButton(CGRect Rect, string Label, FlightButtonKind Kind);

    // The weapon row (bottom-center, above the ticker): the seven controls in reach order -
    // the two holds at the row's ends (the triggers under the thumbs), the Fox presses between.
    private static readonly FlightButton[] FlightButtons =
    [
        new(new CGRect(WeaponRowX + 0 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "AB", FlightButtonKind.Afterburner),
        new(new CGRect(WeaponRowX + 1 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "FOX 1", FlightButtonKind.LaunchIr),
        new(new CGRect(WeaponRowX + 2 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "FOX 2", FlightButtonKind.LaunchSarh),
        new(new CGRect(WeaponRowX + 3 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "FOX 3", FlightButtonKind.LaunchArh),
        new(new CGRect(WeaponRowX + 4 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "GUN", FlightButtonKind.Gun),
        new(new CGRect(WeaponRowX + 5 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "CYCLE", FlightButtonKind.CycleTarget),
        new(new CGRect(WeaponRowX + 6 * (WeaponBtnW + WeaponBtnGap), WeaponRowY, WeaponBtnW, WeaponRowH), "CM", FlightButtonKind.Countermeasures),
    ];

    // CAL (the tilt's neutral-pose tap): bottom-left, clear of the stick's ring but inside its
    // hit zone - the routing checks CAL before the zone's claim.
    private static readonly CGRect CalRect = new(CalX, CalY, CalW, CalH);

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

            // The flight controls first (they own the bottom-left + bottom-center bands; the
            // HUD buttons stay clear of both): the weapon row, CAL, then the stick's zone.
            if (HandleFlightTouchBegan(touch, dx, dy))
            {
                continue;
            }

            foreach (var button in ActiveButtons())
            {
                var r = button.Rect;
                if (Contains(r, dx, dy))
                {
                    button.Action();
                    break; // one button per touch (the buttons never overlap)
                }
            }
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        base.TouchesMoved(touches, evt);
        foreach (var touch in touches.Cast<UITouch>())
        {
            if (touch == _stickTouch)
            {
                UpdateStickVector(touch); // the knob tracks the thumb; the sample reads it per frame
            }
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        ReleaseFlightTouch(touches);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        ReleaseFlightTouch(touches);
    }

    /// <summary>
    /// The flight controls' began routing: true when the touch landed on one of them (the
    /// caller skips the HUD-button pass). The order is specific-first: the weapon row, then CAL
    /// (it sits inside the stick's hit zone), then the zone's claim (a second touch on the zone
    /// while the stick runs is ignored - one thumb flies the stick). The presses queue onto the
    /// pilot's seam only while the battle runs (a paused burst would fire on resume - the
    /// Windows pump's gate, ride for ride); the holds / toggle / CAL / stick answer regardless
    /// (their state is inert while the sim holds).
    /// </summary>
    private bool HandleFlightTouchBegan(UITouch touch, double x, double y)
    {
        if (_state != State.Flying || _battleOver)
        {
            return false; // the menu / the battle-over overlay fly no controls
        }

        foreach (var button in FlightButtons)
        {
            if (!Contains(button.Rect, x, y))
            {
                continue;
            }

            switch (button.Kind)
            {
                case FlightButtonKind.Afterburner:
                    _afterburnerOn = !_afterburnerOn; // a toggle: the slot carries the state, the mapper reads the hold
                    break;
                case FlightButtonKind.Gun:
                    _gunTouch = touch; // the hold: armed while the touch lives (Ended/Canceled disarm)
                    _gunHeld = true;
                    break;
                case FlightButtonKind.LaunchIr when !_paused:
                    _pilot?.QueueCommand(ManualCommandKind.LaunchIr);
                    break;
                case FlightButtonKind.LaunchSarh when !_paused:
                    _pilot?.QueueCommand(ManualCommandKind.LaunchSarh);
                    break;
                case FlightButtonKind.LaunchArh when !_paused:
                    _pilot?.QueueCommand(ManualCommandKind.LaunchArh);
                    break;
                case FlightButtonKind.CycleTarget when !_paused:
                    _pilot?.QueueCommand(ManualCommandKind.CycleTarget);
                    break;
                case FlightButtonKind.Countermeasures when !_paused:
                    _pilot?.QueueCommand(ManualCommandKind.DeployCountermeasures);
                    break;
            }

            return true;
        }

        // CAL: the tilt's neutral-pose tap (a no-op without a live snapshot - the simulator).
        if (Contains(CalRect, x, y))
        {
            _motion.Calibrate();
            return true;
        }

        // The stick's zone: the first free touch claims it; the vector centers on the touch
        // (the standard virtual-stick behavior - the knob jumps to the thumb, no re-centering tap).
        if (_stickTouch is null &&
            Math.Abs(x - StickCenterX) <= StickZoneHalf &&
            Math.Abs(y - StickCenterY) <= StickZoneHalf)
        {
            _stickTouch = touch;
            UpdateStickVector(touch);
            return true;
        }

        return false;
    }

    /// <summary>Releases the stick's claim / the gun's hold when their touch ends or is
    /// canceled (a system gesture stealing the touch must not leave the jet banked / the gun
    /// hot). The afterburner toggle is state, not a touch - it survives.</summary>
    private void ReleaseFlightTouch(NSSet touches)
    {
        foreach (var touch in touches.Cast<UITouch>())
        {
            if (touch == _stickTouch)
            {
                _stickTouch = null;
                _stickX = 0.0;
                _stickY = 0.0;
            }

            if (touch == _gunTouch)
            {
                _gunTouch = null;
                _gunHeld = false;
            }
        }
    }

    /// <summary>The stick's normalized vector from the touching point: the offset from the
    /// ring's center over the ring's radius, clamped to ±1 per axis, y-flipped (the screen's
    /// +y down is the stick's down = dive; the slot's convention is up = +1 = climb - the
    /// ControlSlot contract's "the glue flips the raw axis").</summary>
    private void UpdateStickVector(UITouch touch)
    {
        var (scale, offsetX, offsetY) = Layout();
        var point = touch.LocationInView(this);
        var dx = (point.X - offsetX) / scale - StickCenterX;
        var dy = (point.Y - offsetY) / scale - StickCenterY;
        _stickX = Math.Clamp(dx / StickRadius, -1.0, 1.0);
        _stickY = Math.Clamp(-dy / StickRadius, -1.0, 1.0);
    }

    private static bool Contains(CGRect rect, double x, double y) =>
        x >= rect.X && x < rect.X + rect.Width && y >= rect.Y && y < rect.Y + rect.Height;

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
        TextCenter(context, "IOS COCKPIT", ScreenCenterX, 260, 2.0, CgDim);

        if (_menu.Error is { } error)
        {
            TextCenter(context, "ERROR : " + Trunc(error, 90), ScreenCenterX, 700, 2.0, CgRed);
            return; // the broken menu shows the error; the buttons are gone with it
        }

        TextCenter(context, $"SEED  {_menu.Seed}", ScreenCenterX, 408, Scale, CgGreen);

        var airframe = Trunc(_menu.SelectedAirframe, 26);
        var counter = _menu.Airframes.Count == 0 ? "" : $"   {_menu.AirframeIndex + 1} / {_menu.Airframes.Count}";
        TextCenter(context, $"AIRFRAME  {airframe}{counter}", ScreenCenterX, 498, Scale, CgGreen);

        TextCenter(context, "TILT + STICK STEERING, WEAPON TOUCH - CAL SETS THE TILT'S NEUTRAL POSE", ScreenCenterX, 760, 1.0, CgDim);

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

        // The flight controls (M3): hidden once the battle is decided (the overlay's picture),
        // drawn while paused too (the controls' state is inert there, and the pilot still sees
        // what the jet is flying on).
        if (!_battleOver)
        {
            DrawFlightControls(context);
            DrawSteerStatus(context);
        }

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

    /// <summary>
    /// The flight controls (M3): the stick's ring + knob over the scope (thin/dim rings - the
    /// picture shows through; the thumb rests there), the weapon row above the ticker (AB +
    /// GUN amber while their state is live - the two stateful controls read at a glance), and
    /// CAL in the corner (green once a neutral pose is captured). Same primitives as the HUD
    /// buttons: the controls read as part of the picture, not an overlay.
    /// </summary>
    private void DrawFlightControls(CGContext context)
    {
        // The stick: the ring, the center dot, the knob at the vector's end (green while the
        // touch claims it, dim at rest - the knob sits at the ring's edge minus its own radius).
        Circle(context, StickCenterX, StickCenterY, StickRadius, CgDim);
        Rect(context, StickCenterX - 2, StickCenterY - 2, 4, 4, CgDim);
        var knobX = StickCenterX + _stickX * (StickRadius - KnobRadius);
        var knobY = StickCenterY - _stickY * (StickRadius - KnobRadius);
        Circle(context, knobX, knobY, KnobRadius, _stickTouch is not null ? CgGreen : CgDim);

        // The weapon row: the boxes + the labels (the two holds toggle amber with their state).
        foreach (var button in FlightButtons)
        {
            var active = button.Kind switch
            {
                FlightButtonKind.Afterburner => _afterburnerOn,
                FlightButtonKind.Gun => _gunHeld,
                _ => false,
            };
            var color = active ? CgAmber : CgGreen;
            var r = button.Rect;
            Box(context, r.X, r.Y, r.Width, r.Height, color);
            TextCenter(context, button.Label, r.X + r.Width / 2, r.Y + (r.Height - 7 * Scale) / 2, Scale, color);
        }

        // CAL: the tilt's neutral-pose tap.
        var calColor = _motion.IsCalibrated ? CgGreen : CgDim;
        Box(context, CalRect.X, CalRect.Y, CalRect.Width, CalRect.Height, calColor);
        TextCenter(context, "CAL", CalRect.X + CalRect.Width / 2, CalRect.Y + (CalRect.Height - 7 * Scale) / 2, Scale, calColor);
    }

    /// <summary>
    /// The steering line (the status block's fourth line): which source flies the jet right
    /// now - the stick while its touch claims the slots, the tilt otherwise (CAL marked once a
    /// neutral pose is captured), or the stick when there is no motion to tilt (the simulator).
    /// </summary>
    private void DrawSteerStatus(CGContext context)
    {
        string text;
        CGColor color;
        if (_stickTouch is not null)
        {
            (text, color) = ("STEER : STICK", CgGreen);
        }
        else if (_motion.HasLiveAttitude)
        {
            (text, color) = _motion.IsCalibrated ? ("STEER : TILT CAL", CgGreen) : ("STEER : TILT", CgDim);
        }
        else
        {
            (text, color) = ("STEER : STICK", CgDim);
        }

        TextRight(context, text, 1570, 108, 1.0, color);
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
using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AirCombat.Windows;

/// <summary>
/// The Windows cockpit's game (W1 — the app skeleton + playable HUD, the first unit of the
/// Windows plan): a MonoGame window running the deterministic sim through the canonical tick
/// loop (<c>frontend-shared-core.md</c> § Tick-loop contract — fixed 0.1 s
/// <see cref="BattleSimulation.Tick"/> steps driven by a display-link accumulator; rendering
/// never drives the sim), the menu (seed picker + the airframe picker over the roster), the
/// take-controls seam (the M1 manual flight + weapon commands), and the HUD v1 renderer.
///
/// <para>The assembly stays thin by the two-consumer rule: every piece of testable logic —
/// the tick accumulator, the HUD math, the frame builder, the font — lives in
/// <c>AirCombat.Frontend.Shared</c>; this file is the platform glue (the window, the keys,
/// the draw calls).</para>
/// </summary>
internal sealed class CockpitGame : Game
{
    private const int WindowWidth = 1600;
    private const int WindowHeight = 900; // windowed 16:9 (the plan: windowed 16:9+, borderless-fullscreen ready)

    private enum State
    {
        Menu,
        Flying,
    }

    private readonly GraphicsDeviceManager _graphics;
    private readonly TickLoop _ticks = new();
    private readonly CockpitInput _input = new();
    private readonly MenuState _menu = new();

    private HudRenderer _hud = null!;
    private KeyboardState _previousKeys;
    private State _state = State.Menu;
    private CockpitScenario.Result? _battle;
    private Pilot? _pilot;
    private HudFrame? _frame;
    private bool _paused;
    private bool _battleOver;

    public CockpitGame()
    {
        _graphics = new GraphicsDeviceManager(this);
        _graphics.PreferredBackBufferWidth = WindowWidth;
        _graphics.PreferredBackBufferHeight = WindowHeight;
        _graphics.IsFullScreen = false; // W1 ships windowed; borderless-fullscreen is a viewport toggle later
        Window.Title = "AirCombat — Windows cockpit (W1)";
        IsFixedTimeStep = false; // the tick loop owns the fixed steps; Update runs per render frame
    }

    protected override void Initialize()
    {
        base.Initialize();
        _hud = new HudRenderer(GraphicsDevice);

        // The roster loads once at startup (the data ships beside the exe — the terminal's
        // discovery pattern). A missing / broken data tree lands as the menu's error, not a crash.
        try
        {
            _menu.Airframes = CockpitScenario.LoadRoster();
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or InvalidDataException)
        {
            _menu.Error = $"could not load the aircraft data: {ex.Message}";
        }

        _previousKeys = Keyboard.GetState();
    }

    protected override void Update(GameTime gameTime)
    {
        var keys = Keyboard.GetState();
        var dt = gameTime.ElapsedGameTime.TotalSeconds;

        switch (_state)
        {
            case State.Menu:
                UpdateMenu(keys);
                break;
            case State.Flying:
                UpdateFlying(keys, dt);
                break;
        }

        _previousKeys = keys;
        base.Update(gameTime);
    }

    // --- The menu ------------------------------------------------------------------------------

    private void UpdateMenu(KeyboardState keys)
    {
        if (Pressed(keys, Keys.Escape))
        {
            Exit();
            return;
        }

        if (!_menu.CanLaunch)
        {
            return; // the data is broken: the menu shows the error, nothing to launch
        }

        if (Pressed(keys, Keys.Up))
        {
            _menu.CycleAirframe(-1);
        }

        if (Pressed(keys, Keys.Down))
        {
            _menu.CycleAirframe(1);
        }

        if (Pressed(keys, Keys.Left))
        {
            _menu.AdjustSeed(-1);
        }

        if (Pressed(keys, Keys.Right))
        {
            _menu.AdjustSeed(1);
        }

        if (Pressed(keys, Keys.R))
        {
            _menu.RandomizeSeed();
        }

        if (Pressed(keys, Keys.Enter))
        {
            LaunchBattle(_menu.SelectedAirframe, _menu.Seed);
        }
    }

    private void LaunchBattle(string airframe, int seed)
    {
        try
        {
            _battle = CockpitScenario.Build(airframe, seed);
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or InvalidDataException or ArgumentException)
        {
            _menu.Error = $"could not build the battle: {ex.Message}";
            _menu.Airframes = Array.Empty<string>(); // back to a broken menu, not a crash
            return;
        }

        _pilot = _battle.Sim.GetPilot(_battle.PlayerJet.Id);
        _ticks.Reset();
        _paused = false;
        _battleOver = false;
        _frame = null;
        _state = State.Flying;
    }

    // --- The flight ----------------------------------------------------------------------------

    private void UpdateFlying(KeyboardState keys, double dt)
    {
        if (_battle is not { } battle)
        {
            _state = State.Menu;
            return;
        }

        var sim = battle.Sim;
        var jet = battle.PlayerJet;
        var pilot = _pilot;

        // Pause / release / take controls (the M1 seam's two directions).
        if (Pressed(keys, Keys.P) || Pressed(keys, Keys.Escape))
        {
            _paused = !_paused;
        }

        if (pilot is not null)
        {
            if (Pressed(keys, Keys.T) && pilot.Manual is null && jet.Alive && !jet.Landed)
            {
                pilot.Manual = _input.Manual; // take the stick — the AI path steps aside
            }

            if (Pressed(keys, Keys.Y) && pilot.Manual is not null)
            {
                pilot.Manual = null; // release — the AI adopts the jet again
            }
        }

        if (_paused)
        {
            return; // the battle holds; the frame keeps rendering
        }

        if (_battleOver)
        {
            // The battle is decided: the frame freezes, Enter returns to the menu.
            if (Pressed(keys, Keys.Enter))
            {
                _battle = null;
                _pilot = null;
                _frame = null;
                _state = State.Menu;
            }

            return;
        }

        // Flight commands — written every frame; the sim reads them at the tick boundary.
        if (pilot?.Manual is not null)
        {
            _input.SampleFlight(keys, dt);
            _input.QueueDiscretes(keys, _previousKeys, pilot);
        }

        // The canonical tick loop: fixed 0.1 s steps from the display-link accumulator. The
        // gun is a held trigger — one command per tick it stays held (the M1 discipline).
        var gunHeld = pilot?.Manual is not null && CockpitInput.GunTriggerHeld(keys);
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

    /// <summary>Whether the key went down this frame (a press edge — not a hold).</summary>
    private bool Pressed(KeyboardState keys, Keys key) =>
        keys.IsKeyDown(key) && !_previousKeys.IsKeyDown(key);

    // --- The draw ------------------------------------------------------------------------------

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);

        switch (_state)
        {
            case State.Menu:
                _hud.DrawMenu(_menu);
                break;
            case State.Flying:
                if (_frame is { } frame)
                {
                    _hud.DrawHud(frame, (float)gameTime.TotalGameTime.TotalSeconds, _paused, _battleOver);
                }

                break;
        }

        base.Draw(gameTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hud?.Dispose();
        }

        base.Dispose(disposing);
    }
}

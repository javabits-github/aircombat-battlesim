using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AirCombat.Windows;

/// <summary>
/// The Windows cockpit's game (W1 skeleton + W2 controls + W3 sound): a MonoGame window running the deterministic
/// sim through the canonical tick loop (<c>frontend-shared-core.md</c> section Tick-loop contract  -  fixed
/// 0.1 s <see cref="BattleSimulation.Tick"/> steps driven by a display-link accumulator; rendering never
/// drives the sim), the menu (seed picker + the airframe picker over the roster), the controls
/// remap screen (the editable binding profile), the audio output screen (the endpoint picker -
/// decision #6), the take-controls seam (the M1 manual flight + weapon commands), and the HUD v1 renderer.
///
/// <para><b>W2 input:</b> an XInput gamepad is the primary source  -  <see cref="GamepadInput"/> fills a
/// shared <see cref="InputSample"/> and the shared <see cref="InputMapper"/> turns it into the M1
/// <see cref="ManualInput"/> + command edges (dead zones, smoothing, calibration, remapping all live in
/// the shared library). The W1 keyboard mapping (<see cref="CockpitInput"/>) stays as the out-of-the-box
/// fallback: the gamepad wins whenever a controller is connected, otherwise the keyboard flies. Both
/// routes ride the same M1 seam, and the gamepad's motors carry the haptic cues (see
/// <see cref="VibrationController"/>).</para>
///
/// <para>The assembly stays thin by the two-consumer rule: every piece of testable logic  -  the tick
/// accumulator, the HUD math, the frame builder, the font, the input mapper  -  lives in
/// <c>AirCombat.Frontend.Shared</c>; this file is the platform glue (the window, the device polling,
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
        Settings,
        Audio,
    }

    private readonly GraphicsDeviceManager _graphics;
    private readonly TickLoop _ticks = new();
    private readonly CockpitInput _input = new();      // the keyboard fallback (W1)
    private readonly GamepadInput _gamepad = new();    // the XInput glue (W2)
    private readonly InputMapper _mapper = new();      // the shared mapper (W2)  -  XInput default profile
    private readonly CockpitCueMapper _cueMapper = new(); // the canonical event->cue mapping (W3)
    private readonly VibrationController _vibration;   // the gamepad's haptics bridge (W2/W3)
    private readonly CockpitAudio _audio = new();      // the synth playback bridge (W3 + endpoint selection)
    private readonly MenuState _menu = new();

    private HudRenderer _hud = null!;
    private KeyboardState _previousKeys;
    private State _state = State.Menu;
    private CockpitScenario.Result? _battle;
    private Pilot? _pilot;
    private HudFrame? _frame;
    private RemapState? _remap;
    private bool _profileFromDisk;   // whether the live profile came from the saved file (vs. the default)
    private string? _profileNote;    // a load problem to surface on the settings screen (null when clean)
    private AudioEndpointSettings _audioSettings = new(); // the live endpoint choice (the follow-up's; the system default until saved)
    private bool _audioFromDisk;     // whether the live choice came from the saved file
    private string? _audioNote;      // a load problem to surface on the audio screen (null when clean)
    private AudioState? _audioScreen;
    private bool _paused;
    private bool _battleOver;

    // The 3D chase view (W4): the shared frame builder + chase camera, the platform renderer,
    // and the toggle state (V / DPadLeft; the HUD stays the default view).
    private const double GroundClearance = 8.0; // m the camera is kept clear of the terrain
    private readonly ViewFrameBuilder _viewBuilder = new();
    private readonly ChaseCamera _chase = new();
    private View3D? _view3D;
    private ViewFrame? _viewFrame;
    private bool _view3DEnabled;
    private bool _chaseNeedsSnap; // the next 3D frame snaps the camera to the jet (a launch)

    public CockpitGame()
    {
        _graphics = new GraphicsDeviceManager(this);
        _graphics.PreferredBackBufferWidth = WindowWidth;
        _graphics.PreferredBackBufferHeight = WindowHeight;
        _graphics.IsFullScreen = false; // W1 ships windowed; borderless-fullscreen is a viewport toggle later
        Window.Title = "AirCombat  -  Windows cockpit";
        IsFixedTimeStep = false; // the tick loop owns the fixed steps; Update runs per render frame
        _vibration = new(_gamepad);
    }

    protected override void Initialize()
    {
        base.Initialize();
        _hud = new HudRenderer(GraphicsDevice);
        _view3D = new View3D(GraphicsDevice);

        // The roster loads once at startup (the data ships beside the exe  -  the terminal's
        // discovery pattern). A missing / broken data tree lands as the menu's error, not a crash.
        try
        {
            _menu.Airframes = CockpitScenario.LoadRoster();
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or InvalidDataException)
        {
            _menu.Error = $"could not load the aircraft data: {ex.Message}";
        }

        // The saved control profile (W2): the per-user file when it exists, else the XInput
        // default. A broken file fails loudly  -  the settings screen surfaces it instead of
        // silently dropping bindings; a missing file is the normal first run (no note).
        try
        {
            var saved = RemapStore.Load();
            if (saved is not null)
            {
                _mapper.SetProfile(saved);
                _profileFromDisk = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _profileNote = $"saved controls unreadable: {ex.Message}";
        }

        // The saved audio endpoint choice (W3's follow-up): the per-user file when it exists,
        // else the system default (the pre-follow-up behavior the W5 TV / HDMI route relies on).
        // A broken file fails loudly on the audio screen; a missing file is the normal first run.
        try
        {
            var savedAudio = AudioStore.Load();
            if (savedAudio is not null)
            {
                _audioSettings = savedAudio;
                _audioFromDisk = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _audioNote = $"saved audio settings unreadable: {ex.Message}";
        }

        _previousKeys = Keyboard.GetState();
    }

    protected override void Update(GameTime gameTime)
    {
        var keys = Keyboard.GetState();
        var dt = gameTime.ElapsedGameTime.TotalSeconds;
        var gamepadConnected = _gamepad.Poll(); // fills the sample + snapshots the previous frame's buttons

        switch (_state)
        {
            case State.Menu:
                UpdateMenu(keys);
                break;
            case State.Flying:
                UpdateFlying(keys, dt, gamepadConnected);
                break;
            case State.Settings:
                UpdateSettings(keys);
                break;
            case State.Audio:
                UpdateAudio(keys);
                break;
        }

        _previousKeys = keys;
        base.Update(gameTime);
    }

    // --- The menu ------------------------------------------------------------------------------

    private void UpdateMenu(KeyboardState keys)
    {
        _vibration.Stop();
        _audio.StopAll();

        if (Pressed(keys, Keys.Escape) || _gamepad.JustPressed(ControlSlot.Select))
        {
            Exit();
            return;
        }

        // The controls screen is orthogonal to the battle data  -  reachable even when the roster
        // is broken (fix the bindings, then the menu's error is the only thing left).
        if (Pressed(keys, Keys.S) || _gamepad.JustPressed(ControlSlot.ButtonY))
        {
            OpenSettings();
            return;
        }

        // The audio output screen (decision #6): pick the render endpoint the cockpit plays on.
        if (Pressed(keys, Keys.O) || _gamepad.JustPressed(ControlSlot.ButtonB))
        {
            OpenAudio();
            return;
        }

        if (!_menu.CanLaunch)
        {
            return; // the data is broken: the menu shows the error, nothing to launch
        }

        if (Pressed(keys, Keys.Up) || _gamepad.JustPressed(ControlSlot.DPadUp))
        {
            _menu.CycleAirframe(-1);
        }

        if (Pressed(keys, Keys.Down) || _gamepad.JustPressed(ControlSlot.DPadDown))
        {
            _menu.CycleAirframe(1);
        }

        if (Pressed(keys, Keys.Left) || _gamepad.JustPressed(ControlSlot.DPadLeft))
        {
            _menu.AdjustSeed(-1);
        }

        if (Pressed(keys, Keys.Right) || _gamepad.JustPressed(ControlSlot.DPadRight))
        {
            _menu.AdjustSeed(1);
        }

        if (Pressed(keys, Keys.R) || _gamepad.JustPressed(ControlSlot.ButtonX))
        {
            _menu.RandomizeSeed();
        }

        if (Pressed(keys, Keys.Enter) || _gamepad.JustPressed(ControlSlot.ButtonA))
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
        _mapper.Reset();
        _cueMapper.Reset();
        _vibration.Stop();
        _paused = false;
        _battleOver = false;
        _frame = null;
        _viewBuilder.Reset();   // W4: the 3D view's contact generations start clean
        _viewFrame = null;
        _chaseNeedsSnap = true; // the first 3D frame of the new battle snaps to the jet
        _state = State.Flying;
        _audio.Start(_audioSettings); // the endpoint resolves here (the saved choice, else the system default)
    }

    // --- The settings screen (W2 remap) ----------------------------------------------------------

    private void OpenSettings()
    {
        // The working copy is a clone  -  editing it is cancel-safe: leaving without saving leaves
        // the live profile untouched.
        _remap = new RemapState
        {
            Working = _mapper.Profile.Clone(),
            LoadedFromDisk = _profileFromDisk,
            Message = _profileNote,
        };
        _remap.Refresh();
        _state = State.Settings;
        _vibration.Stop();
    }

    private void UpdateSettings(KeyboardState keys)
    {
        _vibration.Stop();
        _audio.StopAll();

        var remap = _remap;
        if (remap is null)
        {
            _state = State.Menu;
            return;
        }

        // The remap wait: the next raw press edge (axis or button) binds the waiting action;
        // nothing else moves while waiting. ESC / Back cancels the wait.
        if (remap.WaitingAction is { } waiting)
        {
            if (_gamepad.TryTakePressedSlot(out var slot))
            {
                remap.CommitBinding(waiting, slot);
            }
            else if (Pressed(keys, Keys.Escape) || _gamepad.JustPressed(ControlSlot.Select))
            {
                remap.CancelWait();
            }

            return;
        }

        if (Pressed(keys, Keys.Escape) || _gamepad.JustPressed(ControlSlot.Select))
        {
            CloseSettings(); // no save  -  the working clone is dropped, the live profile untouched
            return;
        }

        if (Pressed(keys, Keys.S) || _gamepad.JustPressed(ControlSlot.ButtonB))
        {
            SaveSettings(remap);
            return;
        }

        if (Pressed(keys, Keys.R) || _gamepad.JustPressed(ControlSlot.ButtonX))
        {
            remap.ResetToDefaults();
            return;
        }

        if (Pressed(keys, Keys.Up) || _gamepad.JustPressed(ControlSlot.DPadUp))
        {
            remap.MoveCursor(-1);
        }

        if (Pressed(keys, Keys.Down) || _gamepad.JustPressed(ControlSlot.DPadDown))
        {
            remap.MoveCursor(1);
        }

        if (Pressed(keys, Keys.Left) || _gamepad.JustPressed(ControlSlot.DPadLeft))
        {
            remap.CycleSlot(-1);
        }

        if (Pressed(keys, Keys.Right) || _gamepad.JustPressed(ControlSlot.DPadRight))
        {
            remap.CycleSlot(1);
        }

        if (Pressed(keys, Keys.Enter) || _gamepad.JustPressed(ControlSlot.ButtonA))
        {
            remap.BeginWait();
        }
    }

    private void SaveSettings(RemapState remap)
    {
        try
        {
            RemapStore.Save(remap.Working);

            // The mapper takes ownership of what it's handed  -  pass it a clone so later edits on
            // the settings screen stay cancel-safe until the next save.
            _mapper.SetProfile(remap.Working.Clone());
            remap.LoadedFromDisk = true;
            remap.Message = "saved";
            _profileFromDisk = true;
            _profileNote = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            remap.Message = $"save failed: {ex.Message}";
        }
    }

    private void CloseSettings()
    {
        _remap = null;
        _state = State.Menu;
    }

    // --- The audio output screen (W3's endpoint-selection follow-up) ---------------------------------

    private void OpenAudio()
    {
        // The working copy is a clone  -  editing it is cancel-safe (the settings screen's pattern).
        _audioScreen = new AudioState
        {
            Working = _audioSettings.Clone(),
            LoadedFromDisk = _audioFromDisk,
            Endpoints = AudioEndpointSource.EnumerateRenderEndpoints(),
            Message = _audioNote,
        };
        _audioScreen.Refresh(); // park the cursor on the live choice
        _state = State.Audio;
        _vibration.Stop();
    }

    private void UpdateAudio(KeyboardState keys)
    {
        _vibration.Stop();
        _audio.StopAll();

        var screen = _audioScreen;
        if (screen is null)
        {
            _state = State.Menu;
            return;
        }

        if (Pressed(keys, Keys.Escape) || _gamepad.JustPressed(ControlSlot.Select))
        {
            CloseAudio(); // no save  -  the working clone is dropped, the live choice untouched
            return;
        }

        if (Pressed(keys, Keys.S) || _gamepad.JustPressed(ControlSlot.ButtonB))
        {
            SaveAudio(screen);
            return;
        }

        if (Pressed(keys, Keys.Up) || _gamepad.JustPressed(ControlSlot.DPadUp))
        {
            screen.MoveCursor(-1);
        }

        if (Pressed(keys, Keys.Down) || _gamepad.JustPressed(ControlSlot.DPadDown))
        {
            screen.MoveCursor(1);
        }
    }

    private void SaveAudio(AudioState screen)
    {
        try
        {
            var selected = screen.SelectedEndpoint;
            screen.Working.SelectedEndpointId = selected?.Id;
            screen.Working.SelectedEndpointName = selected?.Name;
            AudioStore.Save(screen.Working);

            // The bridge picks the choice up on the next start / resume (StopAll already ran
            // this frame, so nothing is playing through the old endpoint).
            _audioSettings = screen.Working.Clone();
            screen.LoadedFromDisk = true;
            screen.Message = "saved - applies on the next launch / resume";
            _audioFromDisk = true;
            _audioNote = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            screen.Message = $"save failed: {ex.Message}";
        }
    }

    private void CloseAudio()
    {
        _audioScreen = null;
        _state = State.Menu;
    }

    // --- The flight ----------------------------------------------------------------------------

    private void UpdateFlying(KeyboardState keys, double dt, bool gamepadConnected)
    {
        if (_battle is not { } battle)
        {
            _state = State.Menu;
            return;
        }

        var sim = battle.Sim;
        var jet = battle.PlayerJet;
        var pilot = _pilot;

        // The active source: the gamepad whenever a controller is connected, else the keyboard.
        var useGamepad = gamepadConnected;

        // The mapper runs when the gamepad is active (fills Manual + the command edges + the holds).
        if (useGamepad)
        {
            _mapper.Update(_gamepad.Sample, dt);
        }

        // Pause / release / take controls (the M1 seam's directions)  -  from the active source.
        var pauseEdge = useGamepad ? _mapper.PauseEdge : Pressed(keys, Keys.P) || Pressed(keys, Keys.Escape);
        var takeEdge = useGamepad ? _mapper.TakeEdge : Pressed(keys, Keys.T);
        var releaseEdge = useGamepad ? _mapper.ReleaseEdge : Pressed(keys, Keys.Y);

        if (pauseEdge)
        {
            _paused = !_paused;
            if (_paused)
            {
                _vibration.Stop();
                _audio.StopAll();
            }
            else
            {
                // Resume the continuous layers; the cue mapper keeps its cursor/timers.
                _audio.Start(_audioSettings);
            }
        }

        // The 3D chase view toggle (W4): V on the keyboard, DPadLeft on the gamepad - both free
        // in the XInput default profile (Start is pause; the face buttons / bumpers / triggers
        // are flight commands). The HUD stays the default view; phase 1 is pure 3D (no HUD
        // overlay). Toggling on snaps the camera to the jet's current state, so the first frame
        // never eases in from a stale slot - works while paused too (the scene is frozen).
        if (Pressed(keys, Keys.V) || _gamepad.JustPressed(ControlSlot.DPadLeft))
        {
            _view3DEnabled = !_view3DEnabled;
            if (_view3DEnabled)
            {
                _chase.Snap(jet.Pos, ChaseCamera.ForwardFrom(jet.Heading, jet.Pitch), jet.Airspeed);
                _chaseNeedsSnap = false;
            }
        }

        if (pilot is not null)
        {
            var activeManual = useGamepad ? _mapper.Manual : _input.Manual;
            if (takeEdge && pilot.Manual is null && jet.Alive && !jet.Landed)
            {
                pilot.Manual = activeManual; // take the stick  -  the AI path steps aside
            }

            if (releaseEdge && pilot.Manual is not null)
            {
                pilot.Manual = null; // release  -  the AI adopts the jet again
            }

            // Keep the attached Manual on the active source (a gamepad unplugged mid-flight hands the
            // jet to the keyboard rather than flying it hands-off).
            if (pilot.Manual is not null && !ReferenceEquals(pilot.Manual, activeManual))
            {
                pilot.Manual = activeManual;
            }
        }

        if (_paused)
        {
            return; // the battle holds; the frame keeps rendering (audio/vibration already silenced)
        }

        if (_battleOver)
        {
            _vibration.Stop();
            _audio.StopAll();

            // The battle is decided: the frame freezes, Enter / A returns to the menu.
            if (Pressed(keys, Keys.Enter) || _gamepad.JustPressed(ControlSlot.ButtonA))
            {
                _battle = null;
                _pilot = null;
                _frame = null;
                _viewFrame = null;
                _state = State.Menu;
            }

            return;
        }

        // Flight commands + discrete intents  -  written every frame; the sim reads them at the tick
        // boundary. Only the active source drives the jet.
        var gunHeld = false;
        IReadOnlyList<ManualCommandKind> queued = Array.Empty<ManualCommandKind>();
        if (pilot?.Manual is not null)
        {
            if (useGamepad)
            {
                queued = _mapper.CommandEdges;
                foreach (var command in queued)
                {
                    pilot.QueueCommand(command);
                }

                gunHeld = _mapper.GunHeld;
            }
            else
            {
                _input.SampleFlight(keys, dt);
                _input.QueueDiscretes(keys, _previousKeys, pilot);
                gunHeld = CockpitInput.GunTriggerHeld(keys);
            }
        }

        // The canonical tick loop: fixed 0.1 s steps from the display-link accumulator. The gun is a
        // held trigger  -  one command per tick it stays held (the M1 discipline).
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

        // The 3D view's frame (W4): the same honest picture, interpolated between ticks by the
        // tick loop's Alpha; the chase camera rides it. Only built while the view is on - the
        // HUD view pays nothing for it.
        if (_view3DEnabled)
        {
            _viewFrame = _viewBuilder.Update(jet, sim, _ticks.Alpha);
            if (_chaseNeedsSnap)
            {
                _chase.Snap(_viewFrame.PlayerPos, _viewFrame.PlayerForward, _viewFrame.SpeedMs);
                _chaseNeedsSnap = false;
            }
            else
            {
                _chase.Update(_viewFrame.PlayerPos, _viewFrame.PlayerForward, _viewFrame.SpeedMs, dt);
            }

            // The platform's ground clearance: the sim's own terrain query (the shared camera
            // stays pure - the clamp is the platform's job).
            _chase.ClampAbove(sim.Area.Terrain.HeightAt(_chase.Position.X, _chase.Position.Y) + GroundClearance);
        }

        // Cues after the ticks, so the newest events are folded in. One mapping drives both
        // haptics and audio (the W3 canonical event->cue contract).
        var cues = _cueMapper.Update(dt, gunHeld, queued, _frame, sim.Events);
        _vibration.Apply(cues);
        _audio.Update(cues, dt);
    }

    /// <summary>Whether the key went down this frame (a press edge  -  not a hold).</summary>
    private bool Pressed(KeyboardState keys, Keys key) =>
        keys.IsKeyDown(key) && !_previousKeys.IsKeyDown(key);

    // --- The draw ------------------------------------------------------------------------------

    protected override void Draw(GameTime gameTime)
    {
        // The 3D view (W4) clears to the sky; every other state clears to black.
        GraphicsDevice.Clear(_state == State.Flying && _view3DEnabled ? View3D.SkyColor : Color.Black);

        switch (_state)
        {
            case State.Menu:
                _hud.DrawMenu(_menu);
                break;
            case State.Flying:
                if (_view3DEnabled && _viewFrame is { } view && _battle is { } battle)
                {
                    // Phase 1: pure 3D - the HUD is the other view, not an overlay (the plan).
                    _view3D!.Draw(
                        view, _chase.Position, _chase.LookAt, battle.Sim, battle.PlayerJet.Faction,
                        _graphics.PreferredBackBufferWidth / (float)_graphics.PreferredBackBufferHeight);
                }
                else if (_frame is { } frame)
                {
                    _hud.DrawHud(frame, (float)gameTime.TotalGameTime.TotalSeconds, _paused, _battleOver);
                }

                break;
            case State.Settings:
                if (_remap is { } remap)
                {
                    _hud.DrawRemap(remap);
                }

                break;
            case State.Audio:
                if (_audioScreen is { } audioScreen)
                {
                    _hud.DrawAudio(audioScreen);
                }

                break;
        }

        base.Draw(gameTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _audio.Dispose();
            _hud?.Dispose();
            _view3D?.Dispose();
        }

        base.Dispose(disposing);
    }
}
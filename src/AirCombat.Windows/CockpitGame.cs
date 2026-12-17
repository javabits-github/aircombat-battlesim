using System.Text;
using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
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
/// <para><b>W5 second screen:</b> the TV-mode split (decision #5) - <b>M</b> / <b>DPadRight</b>
/// toggles a borderless window spanning desktop+TV: the HUD holds the desktop monitor's region,
/// the 3D chase view the TV's (both render every frame, same GPU, no encode pipeline); the audio
/// resolve chain follows the picture to the TV (an explicit settings-screen choice still wins).
/// The shared <see cref="TvMode"/> + <see cref="TvLayout"/> own the decisions (CI-covered);
/// <see cref="MonitorSource"/> enumerates the displays and the window glue applies the plan.</para>
///
/// <para><b>W6 cockpit interior:</b> <b>F</b> / <b>Select</b> swaps the 3D view's camera between
/// chase (external, world-up) and cockpit (first-person, rolls with the jet) - the shared <see
/// cref="JetAttitude"/> + <see cref="CockpitCamera"/> own the math (CI-covered); the TV picture
/// is switchable the same way (the second-screen plumbing is untouched).</para>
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
    private const int MsaaSampleCount = 4; // B2 (D4): the back buffer's multisample count - the device clamps it to the adapter's max
    private const int MsaaMaxDimension = 4096; // per side - the driver's multisample back-buffer ceiling (the M-press crash's fix)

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

    // The cockpit view (W6): the first-person camera mode - F / Select swaps the 3D view's
    // camera between chase (external, world-up) and cockpit (first-person, rolls with the jet).
    // The mode forces the 3D view on (the TV-mode pattern); V still toggles the whole view, and
    // the mode persists across that toggle and across battles (the camera is stateless - the
    // shared CockpitCamera is a pure function of the jet's state).
    private bool _cockpitView;

    // The second screen (W5): the shared TV-mode state machine + the window it spans. The mode
    // is in-flight only (the menu always shows the single-window layout); the topology poll keeps
    // the split honest (an unplugged TV auto-deactivates, a rearranged desktop re-spans).
    private const int TopologyPollFrames = 15; // the display poll's cadence (~4 Hz at 60 fps)
    private const double NoticeSeconds = 4.0;  // a TV-mode notice's lifetime on the HUD
    private readonly TvMode _tvMode = new();
    private CockpitLayout? _appliedLayout;     // the layout the window currently spans (null = single-screen)
    private Point _savedWindowPosition;        // where the single-screen window sat before the span (restore target)
    private bool _view3DBeforeTv;              // the V-toggle state the mode suspended (restore on deactivate)
    private int _frameCounter;
    private string? _noticeText;
    private double _noticeRemaining;

    public CockpitGame()
    {
        _graphics = new GraphicsDeviceManager(this);
        _graphics.PreferredBackBufferWidth = WindowWidth;
        _graphics.PreferredBackBufferHeight = WindowHeight;
        _graphics.IsFullScreen = false; // W1 ships windowed; borderless-fullscreen is a viewport toggle later

        // The M-press crash's root cause (2026-12-16, diagnosed from cockpit-crash.txt): the
        // manager defaults to the Reach profile, which builds the device at Direct3D feature
        // level 9_3 - whose 2D-texture ceiling (4096 per side) the swap chain's back buffer
        // inherits. The single-screen 1600x900 fits under it; the dual-monitor span does not,
        // and the swap chain refused it - E_INVALIDARG from ResizeBuffers (the 4x attempt) and
        // again from CreateSwapChain (the single-sampled rebuild), both captured. HiDef builds
        // at feature level 11_0 (10_1/10_0 fallback), ceiling 16384 - the span fits with room.
        // Verified in the MonoGame source (GraphicsDeviceManager defaults Reach; the D3D11
        // device maps Reach -> 9_3 first, HiDef -> 11_0) and the community's "crashes over
        // 4096px" thread (same E_INVALIDARG, same fix). Nothing in the renderer is profile-
        // specific (BasicEffect + vertex buffers work on both), so this only raises the ceiling.
        _graphics.GraphicsProfile = GraphicsProfile.HiDef;

        // B2 (D4): 4x MSAA on the back buffer. The manager's own PreferMultiSampling would ask
        // for the platform maximum (not 4x), so the count rides the documented override path:
        // PreparingDeviceSettings fires at device creation and again on every ApplyChanges (the
        // W5 TV toggle), and the device clamps the request to the adapter's supported count
        // (power of two, via CheckMultisampleQualityLevels) - an adapter that cannot do 4x
        // falls back gracefully instead of failing. The count is also size-aware (the M-press
        // crash's fix, 2026-12-16): the dual-4K span's back buffer is wider than the driver's
        // multisample ceiling, so the span asks for 0 and MonoGame rebuilds the swap chain (the
        // description change is what triggers the rebuild - GraphicsDevice.DirectX:
        // CreateSizeDependentResources); the device-resident resources survive either way.
        _graphics.PreparingDeviceSettings += OnPreparingDeviceSettings;

        Window.Title = "AirCombat  -  Windows cockpit";
        IsFixedTimeStep = false; // the tick loop owns the fixed steps; Update runs per render frame
        _vibration = new(_gamepad);
    }

    /// <summary>The MSAA override (B2 + the M-press crash's fix): the device settings event fires
    /// before every device creation and reset, so the back buffer always asks for
    /// <see cref="MsaaSampleCount"/> x - the device clamps the count to what the adapter supports
    /// (0 when it supports none) - while the back buffer fits <see cref="MsaaMaxDimension"/> per
    /// side, and 0 beyond it. The dual-4K TV span's back buffer (two 4K monitors unioned:
    /// 7680x2160 physical, or the DPI-virtualized ~4388x1234 the unaware process sees at 175%
    /// scaling) is wider than the ceiling drivers place on multisampled surfaces (4096 per side
    /// in practice), and the swap chain refused the 4x resize at that size - E_INVALIDARG from
    /// ResizeBuffers, captured in cockpit-crash.txt on 2026-12-16. Single-sampled, the same span
    /// recreates fine, and MonoGame rebuilds the swap chain whenever the sample description
    /// changes (GraphicsDevice.DirectX: CreateSizeDependentResources), so toggling back to
    /// single-screen restores the 4x chain.</summary>
    private static void OnPreparingDeviceSettings(object? sender, PreparingDeviceSettingsEventArgs e)
    {
        var parameters = e.GraphicsDeviceInformation.PresentationParameters;
        parameters.MultiSampleCount =
            parameters.BackBufferWidth <= MsaaMaxDimension && parameters.BackBufferHeight <= MsaaMaxDimension
                ? MsaaSampleCount
                : 0;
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
        _audio.SetEngineClass(_battle.PlayerJet.Model.Propeller); // Track A, D3: the engine bed follows the airframe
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
        // Ignored while TV mode runs (the 3D view is the mode's picture, not a toggle there).
        if (!_tvMode.IsActive && (Pressed(keys, Keys.V) || _gamepad.JustPressed(ControlSlot.DPadLeft)))
        {
            _view3DEnabled = !_view3DEnabled;
            if (_view3DEnabled)
            {
                _chase.Snap(jet.Pos, ChaseCamera.ForwardFrom(jet.Heading, jet.Pitch), jet.Airspeed);
                _chaseNeedsSnap = false;
            }
        }

        // The cockpit view toggle (W6): F on the keyboard, Select on the gamepad - both free in
        // flight (the XInput default profile binds Select only on the menu / settings / audio
        // screens). The mode swaps the camera: chase (external, world-up) <-> cockpit
        // (first-person, rolls with the jet). Like TV mode it forces the 3D view on (the mode is
        // only visible with it); V still toggles the whole view and the mode persists across it.
        // Returning to chase snaps the camera (the V-toggle pattern: the first frame must not
        // ease in from a stale slot). Works while paused too (the scene is frozen). Unlike the
        // V toggle it is NOT gated on TV mode - the TV picture is switchable chase <-> cockpit
        // (the plan: "W5's TV view becomes switchable").
        if (Pressed(keys, Keys.F) || _gamepad.JustPressed(ControlSlot.Select))
        {
            _cockpitView = !_cockpitView;
            if (_cockpitView)
            {
                _view3DEnabled = true;
            }
            else
            {
                _chase.Snap(jet.Pos, ChaseCamera.ForwardFrom(jet.Heading, jet.Pitch), jet.Airspeed);
                _chaseNeedsSnap = false;
            }
        }

        // The second-screen toggle (W5): M on the keyboard, DPadRight on the gamepad - both free
        // in flight (the XInput default profile's flight d-pad uses are Up/Down/Left; DPadRight
        // only steers the menu's seed / the settings' slot cursor). TV mode spans the borderless
        // window over desktop+TV: the HUD holds the desktop monitor's region, the 3D chase view
        // the TV's. Without a second display the activation fails and the shared machine's notice
        // explains why (the single-monitor fallback keeps the W1-W4 layout).
        if (Pressed(keys, Keys.M) || _gamepad.JustPressed(ControlSlot.DPadRight))
        {
            if (_tvMode.IsActive)
            {
                DeactivateTvMode();
            }
            else
            {
                ActivateTvMode(jet);
            }
        }

        // The topology watch (W5): a few-hertz poll while the mode runs - the shared machine
        // decides what a change means (a rearranged desktop re-spans the window; an unplugged TV
        // auto-deactivates with a notice; a TV coming back never re-activates on its own). The
        // poll runs even while paused (the window stays honest through a freeze).
        if (++_frameCounter % TopologyPollFrames == 0)
        {
            // Temporary guard (2026-12-16, the M-press crash): a topology re-plan the platform
            // refuses must not take the flight with it - capture, keep the current window, and
            // let the next poll retry.
            try
            {
                if (_tvMode.Refresh(MonitorSource.EnumerateDisplays()))
                {
                    if (_tvMode.IsActive)
                    {
                        ApplyTvLayout(_tvMode.Layout);
                    }
                    else
                    {
                        RestoreSingleScreenQuiet();
                        _audio.SetTvFallback(null); // the picture is back on the desktop: no TV hint
                        if (!_paused)
                        {
                            _audio.Start(_audioSettings); // re-resolve on the cleared chain
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CrashCapture.Write(ex);
            }
        }

        // The mode's feedback (W5): one-shot notices surface once on the HUD for a few seconds
        // (consumed here, counted down everywhere - pause included).
        if (_tvMode.Notice is { } notice)
        {
            _noticeText = notice;
            _noticeRemaining = NoticeSeconds;
            _tvMode.ConsumeNotice();
        }

        if (_noticeRemaining > 0)
        {
            _noticeRemaining -= dt;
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
                if (_tvMode.IsActive)
                {
                    // The mode is in-flight only: the menu shows the single-window layout again
                    // (audio is already stopped here; the next launch resolves the cleared chain).
                    _tvMode.Deactivate();
                    _view3DEnabled = _view3DBeforeTv;
                    _audio.SetTvFallback(null);
                    RestoreSingleScreen();
                }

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

    // --- The second screen (W5) ----------------------------------------------------------------------

    /// <summary>
    /// Activates TV mode against the current topology (the shared machine owns the decision):
    /// the borderless window spans desktop+TV, the 3D chase view is forced on (the mode's reason
    /// to exist - the camera snaps so the first frame is honest), and the audio resolve chain
    /// gains the TV endpoint hint ahead of the system default (an explicit settings-screen choice
    /// still wins - decision #6). A topology with no second display fails the activation and the
    /// machine's notice explains why; nothing else changes (the single-monitor fallback).
    /// </summary>
    private void ActivateTvMode(Aircraft jet)
    {
        if (!_tvMode.TryActivate(MonitorSource.EnumerateDisplays()))
        {
            return; // the queued notice surfaces on the HUD; the window stays as-is
        }

        _view3DBeforeTv = _view3DEnabled;
        _view3DEnabled = true;
        _chase.Snap(jet.Pos, ChaseCamera.ForwardFrom(jet.Heading, jet.Pitch), jet.Airspeed);
        _chaseNeedsSnap = false;

        // Temporary guard (2026-12-16, the M-press crash): the span is the app's most invasive
        // operation (borderless window placement + swap-chain resize), and a platform that
        // refuses it must not take the flight with it - capture the fault, roll the mode back,
        // and say so on the HUD.
        try
        {
            ApplyTvLayout(_tvMode.Layout);
        }
        catch (Exception ex)
        {
            // Stamp the span's ask into the state line first: the per-frame snapshot predates the
            // press (it showed the single-screen back buffer), so the capture would not carry the
            // dimensions that actually failed.
            CrashCapture.StateLine =
                $"tv-span: backbuffer={_graphics.PreferredBackBufferWidth}x{_graphics.PreferredBackBufferHeight} " +
                $"window=({Window.Position.X},{Window.Position.Y}) borderless={Window.IsBorderless}";
            CrashCapture.Write(ex);
            _tvMode.Deactivate();
            _view3DEnabled = _view3DBeforeTv;
            RestoreSingleScreenQuiet();
            _noticeText = "COULD NOT SPAN THE DISPLAYS - STAYING SINGLE-SCREEN.";
            _noticeRemaining = NoticeSeconds;
            return;
        }

        // The sound follows the picture: the hint is a best-effort name match over the live
        // endpoints (the TV just connected / Miracast paired - enumerate now, not at startup);
        // the bridge re-resolves on the next start (a fresh output per start is its contract).
        _audio.SetTvFallback(FindTvEndpointHint());
        if (!_paused)
        {
            _audio.Start(_audioSettings);
        }
    }

    /// <summary>Deactivates TV mode (the user toggled it off): the window restores itself to the
    /// single-screen layout, the V-toggle state the mode suspended comes back, and the audio
    /// chain drops the TV hint (re-resolved on the next start).</summary>
    private void DeactivateTvMode()
    {
        _tvMode.Deactivate();
        _view3DEnabled = _view3DBeforeTv;
        _audio.SetTvFallback(null);
        RestoreSingleScreenQuiet();
        if (!_paused)
        {
            _audio.Start(_audioSettings);
        }
    }

    /// <summary>Best-effort single-screen restore (the M-press guards' rollback): the window
    /// geometry calls can themselves throw on a hostile topology, and a failed restore must not
    /// crash the flight either - the fault rides to cockpit-crash.txt and the window stays
    /// wherever it is (the draw path falls back to the single-screen picture regardless).</summary>
    private void RestoreSingleScreenQuiet()
    {
        try
        {
            RestoreSingleScreen();
        }
        catch (Exception ex)
        {
            CrashCapture.Write(ex);
        }
    }

    /// <summary>
    /// Applies a planned layout to the window (decision #5's mechanism): a borderless window at
    /// the span's origin, sized to the bounding rectangle of both monitors - the back buffer's
    /// pixels then equal the virtual-desktop pixels the regions speak, so the draw routing maps
    /// region -> viewport -> region transform with no extra math. Windowed-mode ApplyChanges:
    /// the swap chain resizes in place below <see cref="MsaaMaxDimension"/> and is rebuilt
    /// single-sampled above it (the dual-4K span - see OnPreparingDeviceSettings); the
    /// device-resident resources (vertex buffers, textures, the batch, the effects) survive -
    /// no fullscreen transitions anywhere.
    /// </summary>
    private void ApplyTvLayout(CockpitLayout? layout)
    {
        if (layout is not { } plan)
        {
            return;
        }

        if (_appliedLayout is null)
        {
            _savedWindowPosition = Window.Position; // the restore target (virtual-desktop coords)
        }

        _appliedLayout = plan;
        var bounds = plan.WindowBounds;
        Window.IsBorderless = true; // the span reads as one cockpit surface, no chrome over the TV
        Window.Position = new Point(bounds.X, bounds.Y);
        _graphics.PreferredBackBufferWidth = bounds.Width;
        _graphics.PreferredBackBufferHeight = bounds.Height;
        WriteTvSpanDiag(plan); // before the apply: the attempt's full context, whatever the outcome
        _graphics.ApplyChanges();
    }

    /// <summary>Temporary diagnostic (2026-12-16, the M-press crash hunt): one file per span
    /// attempt, written before ApplyChanges - the crash file alone cannot answer "what did the
    /// span ask for, under which profile, on which adapter, over which topology" (and the last
    /// capture's state line didn't even carry the press's own values). This does: the displays
    /// as the OS reports them (their bounds also reveal DPI virtualization - virtualized
    /// monitors read ~2194x1234 at 175%, physical read 3840x2160), the plan, the requested
    /// back buffer, the window's state, the device's profile, and the adapter's name. Removed
    /// once the span is hand-verified.</summary>
    private void WriteTvSpanDiag(CockpitLayout plan)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append("AIRCOMBAT TV-SPAN DIAG (temporary diagnostic, 2026-12-16)").AppendLine();
            sb.Append($"time: {DateTime.Now:O}").AppendLine();
            sb.Append($"profile: {_graphics.GraphicsProfile}").AppendLine();
            sb.Append($"adapter: {GraphicsAdapter.DefaultAdapter.Description}").AppendLine();
            foreach (var display in MonitorSource.EnumerateDisplays())
            {
                sb.Append($"display: {display.Id} bounds={display.Bounds} primary={display.IsPrimary}").AppendLine();
            }

            sb.Append($"plan: hud={plan.HudRegion} view={plan.ViewRegion} window={plan.WindowBounds}").AppendLine();
            sb.Append($"requested backbuffer: {_graphics.PreferredBackBufferWidth}x{_graphics.PreferredBackBufferHeight}").AppendLine();
            sb.Append($"window: pos=({Window.Position.X},{Window.Position.Y}) client={Window.ClientBounds} " +
                      $"borderless={Window.IsBorderless} savedSingleScreen=({_savedWindowPosition.X},{_savedWindowPosition.Y})").AppendLine();
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "tv-span-diag.txt"), sb.ToString());
        }
        catch
        {
            // the diagnostic must never be the cause of a crash
        }
    }

    /// <summary>Restores the single-screen window (the W1-W4 layout): the border is back, the
    /// window returns where it sat before the span, the back buffer returns to 1600x900.</summary>
    private void RestoreSingleScreen()
    {
        _appliedLayout = null;
        Window.IsBorderless = false;
        Window.Position = _savedWindowPosition;
        _graphics.PreferredBackBufferWidth = WindowWidth;
        _graphics.PreferredBackBufferHeight = WindowHeight;
        _graphics.ApplyChanges();
    }

    /// <summary>A planned region in the spanning window's native pixels (the back buffer's
    /// coordinate space): the region's desktop position minus the window's origin.</summary>
    private static LayoutRect ToNative(LayoutRect region, LayoutRect window) =>
        new(region.X - window.X, region.Y - window.Y, region.Width, region.Height);

    /// <summary>The TV endpoint hint for the audio chain (decision #6's best-effort default):
    /// the name-marker match over the live render endpoints; null when nothing matches (the
    /// chain then falls to the system default - and an explicit settings choice always wins).</summary>
    private static string? FindTvEndpointHint() =>
        AudioEndpointSource.FindTvEndpointHint(AudioEndpointSource.EnumerateRenderEndpoints());

    /// <summary>Whether the key went down this frame (a press edge  -  not a hold).</summary>
    private bool Pressed(KeyboardState keys, Keys key) =>
        keys.IsKeyDown(key) && !_previousKeys.IsKeyDown(key);

    // --- The draw ------------------------------------------------------------------------------

    protected override void Draw(GameTime gameTime)
    {
        // Temporary crash capture (2026-12-16): the one-line state the exception alone cannot
        // tell - refreshed every frame, so cockpit-crash.txt carries the context at the fault's
        // moment (was the split running, where did the window sit, what did the back buffer ask
        // for). Removed once the crash is diagnosed.
        CrashCapture.StateLine =
            $"state={_state} tv={_tvMode.IsActive} layout={_tvMode.Layout?.WindowBounds.ToString() ?? "(none)"} " +
            $"view3d={_view3DEnabled} cockpit={_cockpitView} paused={_paused} " +
            $"window=({Window.Position.X},{Window.Position.Y}) borderless={Window.IsBorderless} " +
            $"backbuffer={_graphics.PreferredBackBufferWidth}x{_graphics.PreferredBackBufferHeight}";

        if (_tvMode.IsActive && _state == State.Flying && _tvMode.Layout is { } plan)
        {
            DrawSplitView(plan, gameTime);
            base.Draw(gameTime);
            return;
        }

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
                    var aspect = _graphics.PreferredBackBufferWidth / (float)_graphics.PreferredBackBufferHeight;
                    if (_cockpitView)
                    {
                        _view3D!.DrawCockpit(view, battle.Sim, aspect); // W6: first-person
                    }
                    else
                    {
                        _view3D!.Draw(view, _chase.Position, _chase.LookAt, battle.Sim, battle.PlayerJet.Faction, aspect);
                    }
                }
                else if (_frame is { } frame)
                {
                    _hud.DrawHud(frame, (float)gameTime.TotalGameTime.TotalSeconds, _paused, _battleOver);
                }

                if (_noticeRemaining > 0 && _noticeText is { } notice)
                {
                    _hud.DrawNotice(notice);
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

    /// <summary>
    /// The split draw (W5, decision #5): one back buffer spanning both monitors, two regions, no
    /// RenderTarget2D and no encode pipeline. The whole spanning buffer clears to sky, then:
    /// <list type="bullet">
    /// <item><description>the <b>3D view</b> takes the TV region - the device viewport is set
    /// to the region's rectangle (the D3D11 rasterizer's viewport transform clips every draw to
    /// it - a guaranteed contract, not a hope), with the region's own aspect for the projection;
    /// the camera is whichever mode is active (chase or cockpit, W6);</description></item>
    /// <item><description>the <b>HUD</b> takes the desktop region - the full-back-buffer viewport
    /// is restored first (the sprite batch's projection rides the device viewport at Begin), then
    /// the batch's transform matrix scales the 1600x900 design picture into the region and paints
    /// its own black backing; in windowed mode the back-buffer pixels equal the virtual-desktop
    /// pixels, so pixel space is region space under any batch semantics.</description></item>
    /// </list>
    /// Any gap between the monitors keeps the sky (cosmetic). Both views render every frame -
    /// the HUD is never hidden by the 3D picture; they live side by side.
    /// </summary>
    private void DrawSplitView(CockpitLayout plan, GameTime gameTime)
    {
        // Temporary guard (2026-12-16, the M-press crash): a split frame the platform refuses
        // (viewport, transform, device-reset edge) must not crash-loop the flight - capture the
        // fault, drop the mode (the next frame falls to the single-screen path), and let the
        // user's next M press try the span again.
        try
        {
            DrawSplitViewCore(plan, gameTime);
        }
        catch (Exception ex)
        {
            CrashCapture.Write(ex);
            try
            {
                DeactivateTvMode();
            }
            catch (Exception ex2)
            {
                CrashCapture.Write(ex2);
            }

            _noticeText = "TV SPLIT FAILED - BACK TO SINGLE-SCREEN.";
            _noticeRemaining = NoticeSeconds;
        }
    }

    private void DrawSplitViewCore(CockpitLayout plan, GameTime gameTime)
    {
        var window = plan.WindowBounds;

        GraphicsDevice.Clear(View3D.SkyColor); // the whole spanning back buffer

        // The 3D picture in the TV region: viewport-clipped draws, no render target. The camera
        // mode is the player's here too (W6): chase or cockpit, the TV shows whichever is active.
        var view = ToNative(plan.ViewRegion, window);
        if (_viewFrame is { } frame3D && _battle is { } battle)
        {
            GraphicsDevice.Viewport = new Viewport(view.X, view.Y, view.Width, view.Height);
            var aspect = view.Width / (float)view.Height;
            if (_cockpitView)
            {
                _view3D!.DrawCockpit(frame3D, battle.Sim, aspect);
            }
            else
            {
                _view3D!.Draw(frame3D, _chase.Position, _chase.LookAt, battle.Sim, battle.PlayerJet.Faction, aspect);
            }
        }

        // The HUD in the desktop region: restore the full-back-buffer viewport first (the batch's
        // projection is viewport-derived), then place the picture through the region transform.
        GraphicsDevice.Viewport = new Viewport(
            0, 0, _graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight);
        var hudRegion = ToNative(plan.HudRegion, window);
        if (_frame is { } frame)
        {
            _hud.DrawHud(frame, (float)gameTime.TotalGameTime.TotalSeconds, _paused, _battleOver, hudRegion);
        }

        if (_noticeRemaining > 0 && _noticeText is { } notice)
        {
            _hud.DrawNotice(notice, hudRegion);
        }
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
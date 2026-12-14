using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace AirCombat.Windows;

/// <summary>
/// The XInput gamepad glue (W2): polls MonoGame's <see cref="GamePad"/> and fills a shared
/// <see cref="InputSample"/> the <see cref="InputMapper"/> reads. This is the platform half of the
/// two-consumer rule - the only place a MonoGame input type is touched; the mapper and the binding
/// model stay framework-agnostic, so the iOS front-end feeds the same mapper from CoreMotion.
///
/// <para><b>Orientation:</b> MonoGame reports the thumbsticks with <c>+1 = up / right</c> and the
/// triggers <c>0..1</c> (0 = released), which is exactly the <see cref="ControlSlot"/> convention
/// (+1 = the action's positive direction), so the raw values pass through with no inversion - the
/// mapper's bindings (and the <see cref="InputBinding.Invert"/> flag) own any sign flip a layout
/// wants.</para>
///
/// <para>The first connected controller wins (scanned each frame, so plugging / unplugging mid-session
/// is handled). Vibration drives the same controller's motors (the haptics bridge - the cue logic that
/// feeds it is provisional platform-side until W3 canonicalizes the event->cue mapping).</para>
/// </summary>
internal sealed class GamepadInput
{
    private static readonly PlayerIndex[] CandidateSlots =
    [
        PlayerIndex.One,
        PlayerIndex.Two,
        PlayerIndex.Three,
        PlayerIndex.Four,
    ];

    private readonly InputSample _sample = new();
    private readonly bool[] _prevButtons = new bool[ControlSlots.SlotCount];

    /// <summary>The frame's input sample (filled by <see cref="Poll"/>; zeroed when no pad is connected).</summary>
    public InputSample Sample => _sample;

    /// <summary>Whether a controller is connected this frame (the game prefers the gamepad when true).</summary>
    public bool IsConnected { get; private set; }

    /// <summary>The connected controller's slot (the one vibration drives).</summary>
    public PlayerIndex ActiveIndex { get; private set; } = PlayerIndex.One;

    /// <summary>
    /// Polls the controllers, fills <see cref="Sample"/>, and reports whether one is connected. Call
    /// once per frame before reading the sample. The previous frame's button states are snapshotted
    /// first, so <see cref="JustPressed"/> sees clean press edges.
    /// </summary>
    public bool Poll()
    {
        for (var i = 0; i < _prevButtons.Length; i++)
        {
            _prevButtons[i] = _sample[(ControlSlot)i] >= InputMapper.HoldThreshold;
        }

        IsConnected = false;
        GamePadState state = default;

        foreach (var slot in CandidateSlots)
        {
            var candidate = GamePad.GetState(slot);
            if (candidate.IsConnected)
            {
                IsConnected = true;
                ActiveIndex = slot;
                state = candidate;
                break;
            }
        }

        _sample.Clear();
        if (IsConnected)
        {
            Fill(state);
        }

        return IsConnected;
    }

    /// <summary>
    /// Whether a slot went from released to held this frame - a raw press edge for the menu and the
    /// battle-over screen (the mapper tracks edges for the <i>mapped</i> actions; these are the few
    /// raw buttons outside the binding model).
    /// </summary>
    public bool JustPressed(ControlSlot slot) =>
        _sample[slot] >= InputMapper.HoldThreshold && !_prevButtons[(int)slot];

    /// <summary>
    /// Consumes the first slot that went from released to held this frame, in slot order - the
    /// remap screen's "press any control to bind" capture (the settings screen binds whatever the
    /// player presses next, axis or button; an analog axis counts once it crosses the hold
    /// threshold). Returns false when nothing new was pressed.
    /// </summary>
    public bool TryTakePressedSlot(out ControlSlot slot)
    {
        for (var i = 0; i < ControlSlots.SlotCount; i++)
        {
            if (_sample[(ControlSlot)i] >= InputMapper.HoldThreshold && !_prevButtons[i])
            {
                slot = (ControlSlot)i;
                return true;
            }
        }

        slot = default;
        return false;
    }

    /// <summary>Drives the connected controller's vibration motors (0..1 each).</summary>
    public void SetVibration(double leftMotor, double rightMotor)
    {
        if (!IsConnected)
        {
            return;
        }

        GamePad.SetVibration(ActiveIndex, (float)Math.Clamp(leftMotor, 0.0, 1.0), (float)Math.Clamp(rightMotor, 0.0, 1.0));
    }

    private void Fill(GamePadState state)
    {
        // Sticks: MonoGame's +1 = up / right matches the slot convention - pass through.
        _sample[ControlSlot.LeftStickX] = state.ThumbSticks.Left.X;
        _sample[ControlSlot.LeftStickY] = state.ThumbSticks.Left.Y;
        _sample[ControlSlot.RightStickX] = state.ThumbSticks.Right.X;
        _sample[ControlSlot.RightStickY] = state.ThumbSticks.Right.Y;

        // Triggers: 0..1 (released..pulled).
        _sample[ControlSlot.LeftTrigger] = state.Triggers.Left;
        _sample[ControlSlot.RightTrigger] = state.Triggers.Right;

        // Face buttons + bumpers.
        _sample[ControlSlot.ButtonA] = Down(state, Buttons.A);
        _sample[ControlSlot.ButtonB] = Down(state, Buttons.B);
        _sample[ControlSlot.ButtonX] = Down(state, Buttons.X);
        _sample[ControlSlot.ButtonY] = Down(state, Buttons.Y);
        _sample[ControlSlot.BumperLeft] = Down(state, Buttons.LeftShoulder);
        _sample[ControlSlot.BumperRight] = Down(state, Buttons.RightShoulder);

        // Digital trigger presses + d-pad + start / select.
        _sample[ControlSlot.TriggerLeftPress] = Down(state, Buttons.LeftTrigger);
        _sample[ControlSlot.TriggerRightPress] = Down(state, Buttons.RightTrigger);
        _sample[ControlSlot.DPadUp] = Down(state, Buttons.DPadUp);
        _sample[ControlSlot.DPadDown] = Down(state, Buttons.DPadDown);
        _sample[ControlSlot.DPadLeft] = Down(state, Buttons.DPadLeft);
        _sample[ControlSlot.DPadRight] = Down(state, Buttons.DPadRight);
        _sample[ControlSlot.Start] = Down(state, Buttons.Start);
        _sample[ControlSlot.Select] = Down(state, Buttons.Back);
    }

    private static double Down(GamePadState state, Buttons button) =>
        state.IsButtonDown(button) ? 1.0 : 0.0;
}
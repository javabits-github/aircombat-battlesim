namespace AirCombat.Frontend.Shared;

/// <summary>
/// The device-neutral control vocabulary the shared input mapper speaks (W2 -
/// <c>frontend-shared-core.md</c> section the two-consumer rule: "the input mapping is a
/// source-agnostic <see cref="AirCombat.Core.AI.ManualInput"/> producer (gamepad first,
/// CoreMotion tilt second)"). A platform front-end polls its own hardware (an XInput
/// gamepad, a tilt sensor, touch) and fills an <see cref="InputSample"/> indexed by these
/// slots; the mapper then shapes the slots into flight commands + discrete intents through a
/// <see cref="BindingProfile"/>. No MonoGame / UIKit / key types appear here - the same slots
/// serve every source, so one binding model remaps all of them.
///
/// <para><b>Sign convention:</b> analog axis slots are normalized by the platform glue so that
/// <c>+1</c> is the action's positive direction (stick pushed right / forward = turn right /
/// climb) and triggers read <c>0..1</c> (0 = released, 1 = fully pulled). The mapper owns the
/// shaping (center / gain / dead zone / smoothing) and the unit scale; the glue owns only the
/// physical orientation. A binding's <see cref="InputBinding.Invert"/> flips an axis when a
/// layout wants the opposite sense.</para>
/// </summary>
public enum ControlSlot
{
    // --- Analog axes (bipolar, normalized -1..1; +1 = the action's positive direction) ---------

    /// <summary>Left stick, horizontal - conventionally turn (right = +1).</summary>
    LeftStickX = 0,

    /// <summary>Left stick, vertical - conventionally climb (up = +1; the glue flips the raw axis).</summary>
    LeftStickY = 1,

    /// <summary>Right stick, horizontal - conventionally roll (right = +1).</summary>
    RightStickX = 2,

    /// <summary>Right stick, vertical - conventionally throttle trim (up = +1).</summary>
    RightStickY = 3,

    // --- Analog triggers (unipolar, 0..1; 0 = released, 1 = fully pulled) ----------------------

    /// <summary>Left trigger, analog position 0..1.</summary>
    LeftTrigger = 4,

    /// <summary>Right trigger, analog position 0..1.</summary>
    RightTrigger = 5,

    // --- Digital buttons (0 = released, 1 = held) ----------------------------------------------

    /// <summary>Face button A (the South / bottom button on an Xbox-layout pad).</summary>
    ButtonA = 6,

    /// <summary>Face button B (the East / right button).</summary>
    ButtonB = 7,

    /// <summary>Face button X (the West / left button).</summary>
    ButtonX = 8,

    /// <summary>Face button Y (the North / top button).</summary>
    ButtonY = 9,

    /// <summary>Left bumper / shoulder (LB).</summary>
    BumperLeft = 10,

    /// <summary>Right bumper / shoulder (RB).</summary>
    BumperRight = 11,

    /// <summary>Left trigger, digital press (pulled past the press threshold).</summary>
    TriggerLeftPress = 12,

    /// <summary>Right trigger, digital press (pulled past the press threshold).</summary>
    TriggerRightPress = 13,

    /// <summary>D-pad up.</summary>
    DPadUp = 14,

    /// <summary>D-pad down.</summary>
    DPadDown = 15,

    /// <summary>D-pad left.</summary>
    DPadLeft = 16,

    /// <summary>D-pad right.</summary>
    DPadRight = 17,

    /// <summary>Start / menu / options.</summary>
    Start = 18,

    /// <summary>Select / view / back.</summary>
    Select = 19,

    /// <summary>Sentinel - one past the last real slot; sizes the sample's storage. Never a real input.</summary>
    Count = 20,
}

/// <summary>Helpers for classifying a <see cref="ControlSlot"/> (axis vs. button, analog vs. digital).</summary>
public static class ControlSlots
{
    /// <summary>
    /// Whether the slot is an analog axis carrying a continuous value (a thumbstick or a
    /// trigger). Digital buttons read 0/1 and are not shaped as axes.
    /// </summary>
    public static bool IsAnalog(this ControlSlot slot) =>
        slot is ControlSlot.LeftStickX or ControlSlot.LeftStickY
            or ControlSlot.RightStickX or ControlSlot.RightStickY
            or ControlSlot.LeftTrigger or ControlSlot.RightTrigger;

    /// <summary>
    /// Whether the slot reads as a unipolar analog source (0..1 - a trigger) rather than a
    /// bipolar axis (-1..1 - a thumbstick). Triggers shape their dead zone from the released
    /// end; sticks from the center.
    /// </summary>
    public static bool IsUnipolar(this ControlSlot slot) =>
        slot is ControlSlot.LeftTrigger or ControlSlot.RightTrigger;

    /// <summary>
    /// Whether the slot is a digital button (0/1). Press-edge and hold semantics apply to these.
    /// </summary>
    public static bool IsButton(this ControlSlot slot) => !slot.IsAnalog();

    /// <summary>The number of real slots (the <see cref="ControlSlot.Count"/> sentinel's value).</summary>
    public static int SlotCount => (int)ControlSlot.Count;
}
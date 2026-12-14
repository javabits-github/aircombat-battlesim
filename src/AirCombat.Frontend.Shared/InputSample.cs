namespace AirCombat.Frontend.Shared;

/// <summary>
/// One render frame's raw inputs, indexed by <see cref="ControlSlot"/> (W2). The platform
/// glue fills a sample each frame - an XInput <c>GamePadState</c> on Windows, a CoreMotion
/// attitude on iOS - normalizing each slot to its convention (analog axes -1..1 with +1 = the
/// action's positive direction, triggers 0..1, buttons 0/1). The <see cref="InputMapper"/>
/// reads the sample; it never writes it.
///
/// <para>The sample is a flat <see cref="double"/> array over the slot vocabulary, so filling
/// and reading are index operations and a front-end can reuse one instance across frames
/// (no per-frame allocation). Values are clamped to their slot's natural range on read by the
/// mapper's shaping, so a glue that over-drives a slot is harmless.</para>
/// </summary>
public sealed class InputSample
{
    private readonly double[] _values = new double[ControlSlots.SlotCount];

    /// <summary>
    /// The raw value of a slot. Axes read -1..1 (triggers 0..1), buttons 0/1. Out-of-range
    /// values are stored as-is; the mapper's shaping clamps them.
    /// </summary>
    public double this[ControlSlot slot]
    {
        get => _values[(int)slot];
        set => _values[(int)slot] = value;
    }

    /// <summary>Sets a slot to a held button (1.0).</summary>
    public void Press(ControlSlot slot) => _values[(int)slot] = 1.0;

    /// <summary>Sets a slot to released (0.0).</summary>
    public void Release(ControlSlot slot) => _values[(int)slot] = 0.0;

    /// <summary>Zeroes every slot (a frame with no input - e.g. a gamepad that disconnected).</summary>
    public void Clear() => Array.Clear(_values);

    /// <summary>
    /// The largest absolute analog value in the sample - a cheap "is anything moving" probe the
    /// front-ends use to decide whether a source is active (a stick at rest vs. being flown).
    /// </summary>
    public double MaxAnalogMagnitude()
    {
        var max = 0.0;
        foreach (var slot in AnalogSlots)
        {
            var v = Math.Abs(_values[(int)slot]);
            if (v > max)
            {
                max = v;
            }
        }

        return max;
    }

    /// <summary>The analog slots (sticks + triggers), in a stable order.</summary>
    public static ControlSlot[] AnalogSlots { get; } =
    [
        ControlSlot.LeftStickX,
        ControlSlot.LeftStickY,
        ControlSlot.RightStickX,
        ControlSlot.RightStickY,
        ControlSlot.LeftTrigger,
        ControlSlot.RightTrigger,
    ];
}
namespace AirCombat.Frontend.Shared;

/// <summary>
/// One action's binding: which <see cref="ControlSlot"/> drives it and how the mapper shapes the
/// raw slot value (W2). The binding is the unit the remap UI edits and the unit a
/// <see cref="BindingProfile"/> stores; the shaping fields double as the lightweight calibration
/// (center trims stick drift, gain scales sensitivity, dead zone ignores the rest position,
/// smoothing low-passes a noisy source such as tilt).
///
/// <para>Which shaping fields apply depends on the bound <see cref="ManualAction"/>: axis actions
/// use <see cref="Center"/> / <see cref="Gain"/> / <see cref="DeadZone"/> / <see cref="SmoothTau"/>
/// / <see cref="Unipolar"/>; hold and press actions read their slot as a bool (held past a
/// threshold) and ignore them; rate actions (throttle trim) use <see cref="Rate"/>.</para>
/// </summary>
public sealed class InputBinding
{
    /// <summary>The action this binding drives.</summary>
    public ManualAction Action { get; set; }

    /// <summary>The control slot the action reads.</summary>
    public ControlSlot Slot { get; set; }

    /// <summary>Flips the shaped axis value (a layout that wants the opposite sense - e.g. climb on a down-pull axis).</summary>
    public bool Invert { get; set; }

    /// <summary>
    /// The raw value's rest center (stick drift trim; 0 by default). Applied before gain:
    /// <c>(raw - center) * gain</c>. Triggers default to 0 (no drift).
    /// </summary>
    public double Center { get; set; }

    /// <summary>Sensitivity multiplier on the centered value (1 = unity). Calibration scales this.</summary>
    public double Gain { get; set; } = 1.0;

    /// <summary>
    /// Dead zone as a fraction of the slot's range [0, 1). Values inside the zone read as the
    /// rest value; the remainder is rescaled to the full range so full deflection still saturates.
    /// </summary>
    public double DeadZone { get; set; }

    /// <summary>
    /// Smoothing time constant in seconds (an exponential low-pass). 0 = instant (no smoothing);
    /// a noisy source (tilt) or a twitchy stick wants a small positive tau.
    /// </summary>
    public double SmoothTau { get; set; }

    /// <summary>
    /// Whether the slot is a unipolar analog source (0..1 - a trigger) rather than a bipolar axis
    /// (-1..1 - a stick). Unipolar slots shape their dead zone from the released end, not the center.
    /// </summary>
    public bool Unipolar { get; set; }

    /// <summary>Throttle trim rate per second for a rate action (throttle up / down). Default 0.5/s.</summary>
    public double Rate { get; set; } = 0.5;

    /// <summary>A deep copy (the remap UI clones before editing so a cancel can discard).</summary>
    public InputBinding Clone() => (InputBinding)MemberwiseClone();

    /// <summary>A human-readable line for a settings screen ("Turn: LeftStickX", with calibration hints).</summary>
    public override string ToString() =>
        $"{Action}: {Slot}" +
        (Invert ? " (inverted)" : string.Empty) +
        (Gain != 1.0 ? $" gain {Gain:0.##}" : string.Empty) +
        (DeadZone > 0 ? $" dz {DeadZone:0.##}" : string.Empty) +
        (SmoothTau > 0 ? $" smooth {SmoothTau:0.###}s" : string.Empty);
}
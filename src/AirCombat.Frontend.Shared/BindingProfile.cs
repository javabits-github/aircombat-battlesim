using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// A named set of <see cref="InputBinding"/>s - one per <see cref="ManualAction"/> - plus the
/// presets and the JSON round-trip the remap UI persists (W2). The shared library owns the
/// binding model (the canonical Tier A entry in <c>frontend-shared-core.md</c>); a front-end
/// loads a profile (a preset, or the user's saved file), hands it to an <see cref="InputMapper"/>,
/// and lets the settings screen edit + save it.
///
/// <para>The JSON is human-readable and hand-editable (an explicit field per binding, enums as
/// names). Loading is strict: malformed JSON or an unknown action / slot name throws
/// <see cref="InvalidDataException"/> so a broken file fails loudly at the settings screen
/// instead of silently dropping bindings.</para>
/// </summary>
public sealed class BindingProfile
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly Dictionary<ManualAction, InputBinding> _bindings = new();

    /// <summary>The profile's name (shown in the settings screen; "Custom" for a loaded file without one).</summary>
    public string Name { get; set; } = "Custom";

    /// <summary>Every binding, keyed by action. One binding per action (the dictionary's invariant).</summary>
    public IReadOnlyDictionary<ManualAction, InputBinding> Bindings => _bindings;

    /// <summary>The actions that have a binding, in the enum's declaration order (a stable UI order).</summary>
    public IEnumerable<ManualAction> BoundActions =>
        _bindings.Keys.OrderBy(a => (int)a);

    /// <summary>Finds an action's binding, or null when the action is unbound.</summary>
    public InputBinding? Find(ManualAction action) =>
        _bindings.TryGetValue(action, out var binding) ? binding : null;

    /// <summary>
    /// Binds an action to a slot: updates an existing binding's slot (keeping its shaping) or
    /// creates one with default shaping. Returns the binding the profile now holds.
    /// </summary>
    public InputBinding SetBinding(ManualAction action, ControlSlot slot)
    {
        if (_bindings.TryGetValue(action, out var existing))
        {
            existing.Slot = slot;
            return existing;
        }

        var created = new InputBinding { Action = action, Slot = slot };
        _bindings[action] = created;
        return created;
    }

    /// <summary>Replaces an action's binding wholesale (the remap UI's "apply the edited binding").</summary>
    public void Set(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _bindings[binding.Action] = binding;
    }

    /// <summary>Removes an action's binding (the action contributes nothing afterwards).</summary>
    public bool Remove(ManualAction action) => _bindings.Remove(action);

    /// <summary>A deep copy (editing a clone lets the settings screen cancel without touching the live profile).</summary>
    public BindingProfile Clone()
    {
        var clone = new BindingProfile { Name = Name };
        foreach (var (action, binding) in _bindings)
        {
            clone._bindings[action] = binding.Clone();
        }

        return clone;
    }

    /// <summary>
    /// The default XInput layout (W2): sticks fly, the right trigger is the throttle, the left
    /// trigger is the gun, the bumpers / face buttons carry the weapons and countermeasures, and
    /// the d-pad + Start take / release / pause. Returns a fresh instance each call so a caller
    /// can edit it without mutating the shared preset.
    /// </summary>
    public static BindingProfile XInputDefault
    {
        get
        {
            var profile = new BindingProfile { Name = "XInput (default)" };
            const double stickDeadZone = 0.08;
            const double triggerDeadZone = 0.05;

            profile.Set(new InputBinding { Action = ManualAction.Turn, Slot = ControlSlot.LeftStickX, DeadZone = stickDeadZone });
            profile.Set(new InputBinding { Action = ManualAction.Climb, Slot = ControlSlot.LeftStickY, DeadZone = stickDeadZone });
            profile.Set(new InputBinding { Action = ManualAction.Roll, Slot = ControlSlot.RightStickX, DeadZone = stickDeadZone });
            profile.Set(new InputBinding { Action = ManualAction.ThrottleAxis, Slot = ControlSlot.RightTrigger, Unipolar = true, DeadZone = triggerDeadZone });
            profile.Set(new InputBinding { Action = ManualAction.Afterburner, Slot = ControlSlot.BumperRight });
            profile.Set(new InputBinding { Action = ManualAction.FireGun, Slot = ControlSlot.LeftTrigger, Unipolar = true, DeadZone = triggerDeadZone });
            profile.Set(new InputBinding { Action = ManualAction.LaunchIr, Slot = ControlSlot.ButtonA });
            profile.Set(new InputBinding { Action = ManualAction.LaunchSarh, Slot = ControlSlot.ButtonX });
            profile.Set(new InputBinding { Action = ManualAction.LaunchArh, Slot = ControlSlot.ButtonY });
            profile.Set(new InputBinding { Action = ManualAction.CycleTarget, Slot = ControlSlot.ButtonB });
            profile.Set(new InputBinding { Action = ManualAction.DeployCountermeasures, Slot = ControlSlot.BumperLeft });
            profile.Set(new InputBinding { Action = ManualAction.Pause, Slot = ControlSlot.Start });
            profile.Set(new InputBinding { Action = ManualAction.TakeControls, Slot = ControlSlot.DPadUp });
            profile.Set(new InputBinding { Action = ManualAction.ReleaseControls, Slot = ControlSlot.DPadDown });
            return profile;
        }
    }

    // --- JSON ---------------------------------------------------------------------------------

    /// <summary>Serializes the profile to hand-editable JSON.</summary>
    public string ToJson()
    {
        var file = new BindingProfileFile { Name = Name };
        foreach (var action in BoundActions)
        {
            var b = _bindings[action];
            file.Bindings.Add(new BindingFile
            {
                Action = action.ToString(),
                Slot = b.Slot.ToString(),
                Invert = b.Invert,
                Center = b.Center,
                Gain = b.Gain,
                DeadZone = b.DeadZone,
                SmoothTau = b.SmoothTau,
                Unipolar = b.Unipolar,
                Rate = b.Rate,
            });
        }

        return JsonSerializer.Serialize(file, JsonOptions);
    }

    /// <summary>
    /// Parses a profile from JSON (the remap UI's load path). Throws
    /// <see cref="InvalidDataException"/> on malformed JSON or an unknown action / slot name -
    /// a broken file fails loudly rather than silently dropping bindings.
    /// </summary>
    public static BindingProfile FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        BindingProfileFile? file;
        try
        {
            file = JsonSerializer.Deserialize<BindingProfileFile>(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"the binding profile is not valid JSON: {ex.Message}", ex);
        }

        if (file is null)
        {
            throw new InvalidDataException("the binding profile is empty.");
        }

        var profile = new BindingProfile { Name = string.IsNullOrWhiteSpace(file.Name) ? "Custom" : file.Name };
        foreach (var entry in file.Bindings)
        {
            var action = ParseEnum<ManualAction>(entry.Action, nameof(entry.Action));
            var slot = ParseEnum<ControlSlot>(entry.Slot, nameof(entry.Slot));
            profile.Set(new InputBinding
            {
                Action = action,
                Slot = slot,
                Invert = entry.Invert,
                Center = entry.Center,
                Gain = entry.Gain,
                DeadZone = entry.DeadZone,
                SmoothTau = entry.SmoothTau,
                Unipolar = entry.Unipolar,
                Rate = entry.Rate,
            });
        }

        return profile;
    }

    private static T ParseEnum<T>(string? name, string field) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(name) || !Enum.TryParse<T>(name, ignoreCase: false, out var value))
        {
            throw new InvalidDataException($"the binding profile has an unknown {field} '{name}'.");
        }

        return value;
    }

    // --- The JSON shape (explicit fields, enums as names - hand-editable) ----------------------

    private sealed class BindingProfileFile
    {
        public string? Name { get; set; }

        public List<BindingFile> Bindings { get; set; } = [];
    }

    private sealed class BindingFile
    {
        public string? Action { get; set; }

        public string? Slot { get; set; }

        public bool Invert { get; set; }

        public double Center { get; set; }

        public double Gain { get; set; } = 1.0;

        public double DeadZone { get; set; }

        public double SmoothTau { get; set; }

        public bool Unipolar { get; set; }

        public double Rate { get; set; } = 0.5;
    }
}
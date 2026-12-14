using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The settings screen's state (W2's remap UI): the working copy of the binding profile the user
/// edits, the row cursor, the remap wait, and the status line. Pure state - the key / button
/// handling lives with the game loop; the renderer draws whatever this holds (the menu's pattern).
///
/// <para>The working copy is a <see cref="BindingProfile.Clone"/> of the profile in force, so
/// editing is cancel-safe: leaving the screen without saving (or a failed save) leaves the live
/// mapper's profile untouched. <see cref="ResetToDefaults"/> swaps the working copy's bindings for
/// the shared XInput preset's (keeping the user's profile name - the reset changes the bindings,
/// not the file's identity).</para>
/// </summary>
internal sealed class RemapState
{
    private readonly List<ManualAction> _actions = [];

    /// <summary>The profile being edited (a clone - the live profile changes only on save).</summary>
    public required BindingProfile Working { get; init; }

    /// <summary>Whether the working copy came from a saved file (vs. the XInput default).</summary>
    public bool LoadedFromDisk { get; set; }

    /// <summary>The status line (saved / broken file / reset / remap result) - null when quiet.</summary>
    public string? Message { get; set; }

    /// <summary>The action waiting for a control press (the remap wait) - null when not waiting.</summary>
    public ManualAction? WaitingAction { get; private set; }

    /// <summary>The row cursor into <see cref="Actions"/>.</summary>
    public int Cursor { get; private set; }

    /// <summary>The bound actions in the enum's order (the stable row list; rebuilt by <see cref="Refresh"/>).</summary>
    public IReadOnlyList<ManualAction> Actions => _actions;

    /// <summary>The selected row's action, or null when nothing is bound.</summary>
    public ManualAction? SelectedAction =>
        _actions.Count == 0 ? null : _actions[Cursor];

    /// <summary>Rebuilds the row list from the working profile and clamps the cursor (after a
    /// reset or a binding that changes the action set).</summary>
    public void Refresh()
    {
        _actions.Clear();
        _actions.AddRange(Working.BoundActions);
        Cursor = Math.Clamp(Cursor, 0, Math.Max(0, _actions.Count - 1));
    }

    /// <summary>Moves the row cursor with wrap (both directions).</summary>
    public void MoveCursor(int delta)
    {
        if (_actions.Count == 0)
        {
            return;
        }

        var n = _actions.Count;
        Cursor = ((Cursor + delta) % n + n) % n;
    }

    /// <summary>Cycles the selected row's slot with wrap over the real slots (the <see
    /// cref="ControlSlot.Count"/> sentinel is never a candidate).</summary>
    public void CycleSlot(int delta)
    {
        if (SelectedAction is not { } action || Working.Find(action) is not { } binding)
        {
            return;
        }

        var slots = (int)ControlSlot.Count;
        var next = (ControlSlot)((((int)binding.Slot + delta) % slots + slots) % slots);
        Working.SetBinding(action, next);
    }

    /// <summary>Starts the remap wait for the selected action (the screen then listens for the
    /// next control press).</summary>
    public void BeginWait()
    {
        var action = SelectedAction;
        if (action is not null)
        {
            WaitingAction = action;
            Message = null;
        }
    }

    /// <summary>Cancels the remap wait (the selection stays put).</summary>
    public void CancelWait() => WaitingAction = null;

    /// <summary>Applies a captured press: binds the waiting action to <paramref name="slot"/> and
    /// ends the wait.</summary>
    public void CommitBinding(ManualAction action, ControlSlot slot)
    {
        Working.SetBinding(action, slot);
        WaitingAction = null;
        Message = $"{action} -> {slot}";
        Refresh(); // a SetBinding on a previously unbound action grows the row list
    }

    /// <summary>Replaces the working copy's bindings with the shared XInput preset's (a fresh
    /// preset instance per call - the shared preset is never mutated). Keeps the profile name.</summary>
    public void ResetToDefaults()
    {
        var defaults = BindingProfile.XInputDefault;
        foreach (var action in _actions.ToArray())
        {
            Working.Remove(action);
        }

        foreach (var action in defaults.BoundActions)
        {
            Working.Set(defaults.Find(action)!);
        }

        WaitingAction = null;
        Message = "reset to the XInput default";
        Refresh();
    }
}
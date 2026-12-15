namespace AirCombat.Frontend.Shared;

/// <summary>
/// The TV-mode state machine (W5 - the second screen, decision #5): whether the cockpit is
/// running the split (3D on the TV, HUD on the desktop) and what a topology change does to it.
/// Pure state - the platform polls the display topology and applies the resulting layout to its
/// window; the CI-covered decisions live here.
///
/// <para>The mode is user-toggled (in-flight) and display-topology-driven: activation needs a
/// plannable topology (<see cref="TvLayout.Plan"/> - at least two displays); while active, a
/// topology poll re-plans in place (a rearranged desktop re-spans the window) or auto-deactivates
/// with a notice when the split stops being plannable (the TV was unplugged - the window restores
/// itself to the single-screen layout). Notices are one-shot strings the platform consumes and
/// surfaces (the HUD's notice line); they are the mode's only user feedback channel.</para>
/// </summary>
public sealed class TvMode
{
    private string? _notice;

    /// <summary>Whether the split is running (the window spans desktop+TV; the 3D view is forced
    /// on - the TV's picture is the mode's reason to exist).</summary>
    public bool IsActive { get; private set; }

    /// <summary>The planned split while active (null when inactive). The platform re-applies its
    /// window when this changes (records carry value equality - a no-op poll changes nothing).</summary>
    public CockpitLayout? Layout { get; private set; }

    /// <summary>The pending one-shot notice (null when none), or null after
    /// <see cref="ConsumeNotice"/>.</summary>
    public string? Notice => _notice;

    /// <summary>
    /// Attempts to activate the mode against the current topology. True when the split is
    /// planned and active; false when the topology cannot host it (a single display) - the
    /// mode stays off and a notice explains why (the single-monitor fallback keeps the
    /// one-window layout).
    /// </summary>
    public bool TryActivate(IReadOnlyList<DisplayInfo> displays)
    {
        var layout = TvLayout.Plan(displays);
        if (layout is null)
        {
            _notice = "TV MODE NEEDS A SECOND DISPLAY - STAYING SINGLE-SCREEN.";
            return false;
        }

        IsActive = true;
        Layout = layout;
        return true;
    }

    /// <summary>Deactivates the mode (the user toggled it off): the state clears, the platform
    /// restores the single-screen window. A pending notice is untouched (the platform consumes
    /// notices on its own schedule).</summary>
    public void Deactivate()
    {
        IsActive = false;
        Layout = null;
    }

    /// <summary>
    /// Re-plans against the current topology (the platform polls while the mode is active).
    /// While active: the layout updates in place when the split moved (a rearranged desktop), or
    /// the mode auto-deactivates with a notice when the split is no longer plannable (the TV was
    /// unplugged). Inactive: a no-op.
    /// </summary>
    /// <returns>True when the platform must re-apply its window - the mode flipped (auto-off) or
    /// the planned layout changed.</returns>
    public bool Refresh(IReadOnlyList<DisplayInfo> displays)
    {
        if (!IsActive)
        {
            return false;
        }

        var layout = TvLayout.Plan(displays);
        if (layout is null)
        {
            IsActive = false;
            Layout = null;
            _notice = "THE TV DISPLAY WENT AWAY - BACK TO SINGLE-SCREEN.";
            return true;
        }

        if (layout == Layout)
        {
            return false; // untouched topology: nothing to re-apply
        }

        Layout = layout;
        return true;
    }

    /// <summary>Takes the pending notice and clears it (null when none) - the platform surfaces
    /// it once (the HUD's notice line) rather than for as long as it stays pending.</summary>
    public string? ConsumeNotice()
    {
        var notice = _notice;
        _notice = null;
        return notice;
    }
}

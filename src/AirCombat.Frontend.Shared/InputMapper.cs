using AirCombat.Core.AI;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The source-agnostic input mapper (W2 - <c>frontend-shared-core.md</c> section the two-consumer
/// rule): reads an <see cref="InputSample"/> each frame and produces the M1 seam's outputs - a
/// <see cref="ManualInput"/> (turn / climb / roll / throttle / afterburner), the gun's held
/// state, the discrete <see cref="ManualCommandKind"/> press edges, and the app edges (pause /
/// take / release). The same mapper serves an XInput gamepad today and a CoreMotion tilt rig
/// tomorrow: the platform glue fills the sample, the mapper does the shaping, and both front-ends
/// get one <see cref="ManualInput"/> seam.
///
/// <para>The mapper owns the per-axis <see cref="AxisFilter"/> state (smoothing carries across
/// frames), the throttle integrator, and the press-edge memory; it is driven once per render
/// frame with the frame's elapsed time. It never touches the sim or a <see cref="Pilot"/> - it
/// produces values and edges, and the front-end applies them (attach <see cref="Manual"/> on
/// take, queue <see cref="CommandEdges"/> + the gun per tick). That keeps the mapper pure and
/// unit-testable without a battle.</para>
///
/// <para><b>Unit scale:</b> full axis deflection maps to the sim's own full-authority constants
/// (<see cref="BfmController.MaxTurn"/> / <see cref="BfmController.MaxClimb"/> /
/// <see cref="BfmController.MaxRoll"/>), so the stick commands the same rates the AI's control
/// laws saturate at - one source of truth, no forked numbers. Calibration (the binding's
/// center / gain / dead zone) scales the *command*, not these ceilings.</para>
/// </summary>
public sealed class InputMapper
{
    /// <summary>Full-deflection turn command (rad/s) - the sim's own ceiling (<see cref="BfmController.MaxTurn"/>).</summary>
    public const double TurnFullScale = BfmController.MaxTurn;

    /// <summary>Full-deflection climb command (m/s) - the sim's own ceiling (<see cref="BfmController.MaxClimb"/>).</summary>
    public const double ClimbFullScale = BfmController.MaxClimb;

    /// <summary>Full-deflection roll command (rad/s) - the sim's own ceiling (<see cref="BfmController.MaxRoll"/>).</summary>
    public const double RollFullScale = BfmController.MaxRoll;

    /// <summary>A slot reads as "held" at or above this value (buttons are 0/1; analog sources threshold here).</summary>
    public const double HoldThreshold = 0.5;

    /// <summary>The throttle trim rate per second when a rate binding carries no explicit rate.</summary>
    public const double DefaultThrottleRate = 0.5;

    private readonly List<ManualCommandKind> _commands = [];
    private readonly Dictionary<ManualAction, AxisFilter> _filters = [];
    private readonly Dictionary<ManualAction, Shaping> _filterShaping = [];
    private readonly bool[] _prevHeld = new bool[ControlSlots.SlotCount];
    private double _throttle = 1.0;

    /// <summary>
    /// The jet's <see cref="ManualInput"/> - owned here, updated in place every
    /// <see cref="Update"/>. The front-end attaches this same instance to a
    /// <see cref="Pilot.Manual"/> on take; the sim reads it at the tick boundary.
    /// </summary>
    public ManualInput Manual { get; } = new() { Throttle = 1.0 };

    /// <summary>The binding profile in force (swap it to re-map live - the settings screen does).</summary>
    public BindingProfile Profile { get; private set; }

    /// <summary>Whether the gun trigger is held this frame (the front-end queues one FireGun per tick while true).</summary>
    public bool GunHeld { get; private set; }

    /// <summary>
    /// The discrete sim commands whose press edge fired this frame, in a stable order. Valid
    /// until the next <see cref="Update"/>; the front-end queues each to its
    /// <see cref="Pilot.QueueCommand"/> immediately after updating.
    /// </summary>
    public IReadOnlyList<ManualCommandKind> CommandEdges => _commands;

    /// <summary>Whether the pause action's press edge fired this frame.</summary>
    public bool PauseEdge { get; private set; }

    /// <summary>Whether the take-controls action's press edge fired this frame.</summary>
    public bool TakeEdge { get; private set; }

    /// <summary>Whether the release-controls action's press edge fired this frame.</summary>
    public bool ReleaseEdge { get; private set; }

    /// <summary>Creates a mapper over a profile (the XInput default when none is given).</summary>
    public InputMapper(BindingProfile? profile = null)
    {
        Profile = profile ?? BindingProfile.XInputDefault;
    }

    /// <summary>Swaps the binding profile (rebuilds the axis filters against the new bindings).</summary>
    public void SetProfile(BindingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
        _filters.Clear();
        _filterShaping.Clear();
    }

    /// <summary>
    /// Shapes one frame: updates <see cref="Manual"/>, <see cref="GunHeld"/>, the command edges,
    /// and the app edges from <paramref name="sample"/>. <paramref name="dtSeconds"/> is the
    /// frame's elapsed time (drives smoothing + throttle integration); a negative or NaN value is
    /// treated as zero (no time advance - a paused frame must not move the throttle or glide an
    /// axis). Press edges are computed against the previous frame's held states, which are
    /// refreshed at the end of the call.
    /// </summary>
    public void Update(InputSample sample, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (double.IsNaN(dtSeconds) || dtSeconds < 0.0)
        {
            dtSeconds = 0.0;
        }

        _commands.Clear();
        PauseEdge = false;
        TakeEdge = false;
        ReleaseEdge = false;

        // Flight axes (shaped + scaled to the sim's full-authority constants).
        Manual.Turn = AxisValue(sample, dtSeconds, ManualAction.Turn, TurnFullScale);
        Manual.Climb = AxisValue(sample, dtSeconds, ManualAction.Climb, ClimbFullScale);
        Manual.Roll = AxisValue(sample, dtSeconds, ManualAction.Roll, RollFullScale);

        // Throttle: an absolute axis wins; otherwise the rate-trim pair integrates.
        UpdateThrottle(sample, dtSeconds);

        // Holds (afterburner + gun).
        Manual.Afterburner = IsHeld(sample, ManualAction.Afterburner);
        GunHeld = IsHeld(sample, ManualAction.FireGun);

        // Discrete sim commands (press edges).
        EmitCommand(sample, ManualAction.LaunchIr, ManualCommandKind.LaunchIr);
        EmitCommand(sample, ManualAction.LaunchSarh, ManualCommandKind.LaunchSarh);
        EmitCommand(sample, ManualAction.LaunchArh, ManualCommandKind.LaunchArh);
        EmitCommand(sample, ManualAction.CycleTarget, ManualCommandKind.CycleTarget);
        EmitCommand(sample, ManualAction.DeployCountermeasures, ManualCommandKind.DeployCountermeasures);

        // App edges.
        PauseEdge = PressedThisFrame(sample, ManualAction.Pause);
        TakeEdge = PressedThisFrame(sample, ManualAction.TakeControls);
        ReleaseEdge = PressedThisFrame(sample, ManualAction.ReleaseControls);

        RefreshHeldStates(sample);
    }

    /// <summary>Resets the per-battle state: axes centered, throttle back to full, edges + filters cleared.</summary>
    public void Reset()
    {
        Manual.Turn = 0.0;
        Manual.Climb = 0.0;
        Manual.Roll = 0.0;
        Manual.Throttle = 1.0;
        Manual.Afterburner = false;
        _throttle = 1.0;
        GunHeld = false;
        PauseEdge = false;
        TakeEdge = false;
        ReleaseEdge = false;
        _commands.Clear();
        Array.Clear(_prevHeld);
        foreach (var filter in _filters.Values)
        {
            filter.Reset();
        }
    }

    // --- Internals ------------------------------------------------------------------------------

    private double AxisValue(InputSample sample, double dt, ManualAction action, double fullScale)
    {
        var binding = Profile.Find(action);
        if (binding is null)
        {
            return 0.0;
        }

        var value = GetFilter(action, binding).Next(sample[binding.Slot], dt);
        if (binding.Invert)
        {
            value = -value;
        }

        return value * fullScale;
    }

    private void UpdateThrottle(InputSample sample, double dt)
    {
        var axis = Profile.Find(ManualAction.ThrottleAxis);
        if (axis is not null)
        {
            var value = GetFilter(ManualAction.ThrottleAxis, axis).Next(sample[axis.Slot], dt);
            if (axis.Invert)
            {
                value = 1.0 - value; // an inverted trigger reads "pull less = more power"
            }

            _throttle = Math.Clamp(value, 0.0, 1.0);
            Manual.Throttle = _throttle;
            return;
        }

        var up = Profile.Find(ManualAction.ThrottleUp);
        var down = Profile.Find(ManualAction.ThrottleDown);
        if (up is null && down is null)
        {
            return; // no throttle bound: leave the integrator (and Manual.Throttle) untouched
        }

        var rate = up?.Rate ?? down?.Rate ?? DefaultThrottleRate;
        var direction = 0.0;
        if (up is not null && sample[up.Slot] >= HoldThreshold)
        {
            direction += 1.0;
        }

        if (down is not null && sample[down.Slot] >= HoldThreshold)
        {
            direction -= 1.0;
        }

        _throttle = Math.Clamp(_throttle + direction * rate * dt, 0.0, 1.0);
        Manual.Throttle = _throttle;
    }

    private bool IsHeld(InputSample sample, ManualAction action)
    {
        var binding = Profile.Find(action);
        return binding is not null && sample[binding.Slot] >= HoldThreshold;
    }

    private void EmitCommand(InputSample sample, ManualAction action, ManualCommandKind kind)
    {
        if (PressedThisFrame(sample, action))
        {
            _commands.Add(kind);
        }
    }

    private bool PressedThisFrame(InputSample sample, ManualAction action)
    {
        var binding = Profile.Find(action);
        if (binding is null)
        {
            return false;
        }

        var slot = (int)binding.Slot;
        var held = sample[binding.Slot] >= HoldThreshold;
        return held && !_prevHeld[slot];
    }

    private void RefreshHeldStates(InputSample sample)
    {
        for (var i = 0; i < _prevHeld.Length; i++)
        {
            _prevHeld[i] = sample[(ControlSlot)i] >= HoldThreshold;
        }
    }

    private AxisFilter GetFilter(ManualAction action, InputBinding binding)
    {
        var shaping = new Shaping(binding.Center, binding.Gain, binding.DeadZone, binding.SmoothTau, binding.Unipolar);
        if (_filters.TryGetValue(action, out var existing) && _filterShaping[action] == shaping)
        {
            return existing;
        }

        var filter = new AxisFilter(binding.Center, binding.Gain, binding.DeadZone, binding.SmoothTau, binding.Unipolar);
        _filters[action] = filter;
        _filterShaping[action] = shaping;
        return filter;
    }

    /// <summary>The axis shaping a filter was built from (rebuild detection when a binding is re-shaped).</summary>
    private readonly record struct Shaping(double Center, double Gain, double DeadZone, double SmoothTau, bool Unipolar);
}
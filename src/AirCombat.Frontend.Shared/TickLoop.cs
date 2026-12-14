namespace AirCombat.Frontend.Shared;

/// <summary>
/// The canonical tick loop (<c>frontend-shared-core.md</c> section Tick-loop contract): fixed
/// 0.1 s <see cref="AirCombat.Core.BattleSimulation.Tick"/> steps driven by a display-link
/// accumulator - rendering never drives the sim. The front-end calls <see cref="Advance"/>
/// once per render frame with the frame's elapsed time; the loop returns how many sim ticks
/// to run this frame, and <see cref="Alpha"/> exposes the sub-tick remainder for the renderer
/// to interpolate positions between ticks (60 fps rendering, the sim stays at 10 Hz
/// regardless of the render rate).
///
/// <para>Death-spiral guard: if the renderer falls behind, the backlog is capped at
/// <see cref="MaxStepsPerFrame"/> ticks per frame and the excess carry is dropped - the
/// battle loses time rather than freezing the frame loop trying to catch up. The sim itself
/// stays deterministic: the sim's own 0.1 s steps are unaffected by the render rate, and the
/// M1 input log records what the sim actually read at each tick.</para>
/// </summary>
public sealed class TickLoop
{
    /// <summary>The fixed sim step (seconds) - the <see cref="AirCombat.Core.BattleSimulation.Tick"/> cadence.</summary>
    public const double StepSeconds = 0.1;

    /// <summary>
    /// The maximum sim ticks per render frame (a second of sim at 10 Hz): beyond this the
    /// backlog is dropped rather than the frame loop stalling.
    /// </summary>
    public const int MaxStepsPerFrame = 10;

    private double _carrySeconds;

    /// <summary>The total sim steps run so far (diagnostic - the battle's own tick count is the authoritative one).</summary>
    public long StepsRun { get; private set; }

    /// <summary>
    /// The sub-tick remainder as a fraction of a step, in [0, 1): the renderer's
    /// position-interpolation factor between the last completed tick and the next one.
    /// </summary>
    public double Alpha => _carrySeconds / StepSeconds;

    /// <summary>
    /// Consumes <paramref name="elapsedSeconds"/> of display-link time and returns how many
    /// fixed 0.1 s steps to run this frame. A non-positive or NaN elapsed time consumes
    /// nothing (a paused window or a bad frame timestamp must not advance the battle).
    /// </summary>
    public int Advance(double elapsedSeconds, int maxStepsPerFrame = MaxStepsPerFrame)
    {
        if (double.IsNaN(elapsedSeconds) || elapsedSeconds <= 0.0 || maxStepsPerFrame <= 0)
        {
            return 0;
        }

        _carrySeconds += elapsedSeconds;
        var steps = 0;
        while (_carrySeconds >= StepSeconds && steps < maxStepsPerFrame)
        {
            _carrySeconds -= StepSeconds;
            steps++;
        }

        if (steps == maxStepsPerFrame && _carrySeconds >= StepSeconds)
        {
            // The renderer fell behind: drop the excess backlog (keep a sub-step carry) so a
            // stall does not cascade into a freeze - the battle loses time, the frame loop
            // keeps rendering.
            _carrySeconds = StepSeconds * 0.5;
        }

        StepsRun += steps;
        return steps;
    }

    /// <summary>Resets the accumulator (a new battle starts with a clean carry).</summary>
    public void Reset()
    {
        _carrySeconds = 0.0;
        StepsRun = 0;
    }
}

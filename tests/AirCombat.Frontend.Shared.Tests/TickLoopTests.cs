using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The canonical tick-loop contract (<c>frontend-shared-core.md</c> section Tick-loop contract):
/// fixed 0.1 s steps driven by a display-link accumulator, the sub-tick interpolation factor,
/// and the death-spiral guard. The sim's determinism does not depend on the render rate -
/// these tests pin the accumulator half of that contract.
/// </summary>
public class TickLoopTests
{
    [Fact]
    public void Advance_ExactStep_RunsOneTick_CleanCarry()
    {
        var loop = new TickLoop();

        var steps = loop.Advance(TickLoop.StepSeconds);

        Assert.Equal(1, steps);
        Assert.Equal(0.0, loop.Alpha, 6);
        Assert.Equal(1, loop.StepsRun);
    }

    [Fact]
    public void Advance_PartialStep_RunsNothing_KeepsTheCarry()
    {
        var loop = new TickLoop();

        var steps = loop.Advance(0.05);

        Assert.Equal(0, steps);
        Assert.Equal(0.5, loop.Alpha, 6); // the interpolation factor is exactly the remainder
    }

    [Fact]
    public void Advance_CarryAccumulates_AcrossFrames()
    {
        var loop = new TickLoop();

        Assert.Equal(0, loop.Advance(0.06)); // carry 0.06
        Assert.Equal(1, loop.Advance(0.06)); // carry 0.12 -> one tick, carry 0.02
        Assert.Equal(0.2, loop.Alpha, 6);
        Assert.Equal(1, loop.StepsRun);
    }

    [Fact]
    public void Advance_MultipleSteps_ReturnsThemAll()
    {
        var loop = new TickLoop();

        var steps = loop.Advance(0.35); // 3 ticks, carry 0.05

        Assert.Equal(3, steps);
        Assert.Equal(0.5, loop.Alpha, 6);
    }

    [Fact]
    public void Advance_HugeElapsed_CapsAtMaxSteps_DropsTheBacklog()
    {
        var loop = new TickLoop();

        // A stalled window (or a window drag): a second of sim is plenty; a year of it must
        // not fast-forward the battle into a freeze.
        var steps = loop.Advance(365.0 * 24 * 3600);

        Assert.Equal(TickLoop.MaxStepsPerFrame, steps);
        Assert.InRange(loop.Alpha, 0.0, 1.0); // the carry stays sub-step
        Assert.Equal(TickLoop.MaxStepsPerFrame, loop.StepsRun);
    }

    [Fact]
    public void Advance_CustomCap_HonoursIt()
    {
        var loop = new TickLoop();

        var steps = loop.Advance(1.0, maxStepsPerFrame: 3);

        Assert.Equal(3, steps);
        Assert.Equal(0, loop.Advance(0.0, maxStepsPerFrame: 0)); // a zero cap runs nothing
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    public void Advance_NonPositiveOrNaN_EmitsNothing(double elapsed)
    {
        var loop = new TickLoop();

        Assert.Equal(0, loop.Advance(elapsed));
        Assert.Equal(0, loop.StepsRun);
        Assert.Equal(0.0, loop.Alpha, 6);
    }

    [Fact]
    public void Reset_ClearsTheCarryAndTheCount()
    {
        var loop = new TickLoop();
        loop.Advance(0.25);

        loop.Reset();

        Assert.Equal(0, loop.StepsRun);
        Assert.Equal(0.0, loop.Alpha, 6);
        Assert.Equal(2, loop.Advance(0.25)); // clean slate
    }

    [Fact]
    public void Advance_SameSequence_SameSteps_Deterministic()
    {
        // The render rate must not change the sim: two loops fed the same elapsed sequence
        // run the same ticks (the sim's own determinism lives in Core; this pins the
        // accumulator's half of it).
        var a = new TickLoop();
        var b = new TickLoop();
        double[] frames = [0.016, 0.033, 0.016, 0.05, 0.016, 0.017, 0.12, 0.008];

        var totalA = 0;
        var totalB = 0;
        foreach (var f in frames)
        {
            totalA += a.Advance(f);
            totalB += b.Advance(f);
        }

        Assert.Equal(totalA, totalB);
        Assert.Equal(a.StepsRun, b.StepsRun);
    }
}

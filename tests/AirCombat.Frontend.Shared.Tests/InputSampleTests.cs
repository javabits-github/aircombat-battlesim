using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The per-frame input snapshot: the slot-indexed storage, the press/release/clear helpers, and
/// the "is anything moving" probe the front-ends use to pick an active source.
/// </summary>
public class InputSampleTests
{
    [Fact]
    public void Indexer_StoresAndReadsPerSlot()
    {
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 0.5;
        sample[ControlSlot.ButtonA] = 1.0;
        Assert.Equal(0.5, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(1.0, sample[ControlSlot.ButtonA], 9);
        Assert.Equal(0.0, sample[ControlSlot.RightStickY], 9); // untouched slots read 0
    }

    [Fact]
    public void PressAndRelease_ToggleAButton()
    {
        var sample = new InputSample();
        sample.Press(ControlSlot.ButtonA);
        Assert.Equal(1.0, sample[ControlSlot.ButtonA], 9);
        sample.Release(ControlSlot.ButtonA);
        Assert.Equal(0.0, sample[ControlSlot.ButtonA], 9);
    }

    [Fact]
    public void Clear_ZeroesEverySlot()
    {
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 0.9;
        sample.Press(ControlSlot.Start);
        sample.Clear();
        foreach (var slot in Enum.GetValues<ControlSlot>())
        {
            if (slot != ControlSlot.Count)
            {
                Assert.Equal(0.0, sample[slot], 9);
            }
        }
    }

    [Fact]
    public void MaxAnalogMagnitude_IgnoresButtons_AndFindsTheLargestAxis()
    {
        var sample = new InputSample();
        sample.Press(ControlSlot.ButtonA);   // a button must not count
        sample[ControlSlot.LeftStickX] = -0.3;
        sample[ControlSlot.RightTrigger] = 0.7;
        Assert.Equal(0.7, sample.MaxAnalogMagnitude(), 9);
    }

    [Fact]
    public void AnalogSlots_AreTheSticksAndTriggers()
    {
        Assert.Contains(ControlSlot.LeftStickX, InputSample.AnalogSlots);
        Assert.Contains(ControlSlot.RightTrigger, InputSample.AnalogSlots);
        Assert.DoesNotContain(ControlSlot.ButtonA, InputSample.AnalogSlots);
        Assert.All(InputSample.AnalogSlots, s => Assert.True(s.IsAnalog()));
    }
}
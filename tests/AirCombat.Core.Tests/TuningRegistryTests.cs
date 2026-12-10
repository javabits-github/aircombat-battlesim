using AirCombat.Core;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the central tuning registry's values (B3). The registry is a <i>same-valued</i>
/// move of constants that were scattered through the code (the review's finding), so
/// every pin here is the pre-B3 value: changing one is a deliberate model change —
/// update the pin, re-run the validation matrix, and re-pin the golden if the behavior
/// moves (Track-C territory, per the registry's own doc). The golden test is the
/// end-to-end net; these pins are the direct one.
/// </summary>
public class TuningRegistryTests
{
    [Fact]
    public void The_Ew_Values_Are_The_PreB3_Values()
    {
        Assert.Equal(7_000.0, Tuning.Ew.MawDetectionRange); // the MAW band (TODO N4)
    }

    [Fact]
    public void The_Gate_Values_Are_The_PreB3_Values()
    {
        // The geometry-class quantization bands.
        Assert.Equal(1_000.0, Tuning.Gate.AltBand);
        Assert.Equal(0.2, Tuning.Gate.AspectBand);
        Assert.Equal(0.3, Tuning.Gate.LaunchAspectBand);
        Assert.Equal(100.0, Tuning.Gate.SpeedBand);
        Assert.Equal(0.001, Tuning.Gate.DensityBand);
        Assert.Equal(0.25, Tuning.Gate.ReactionBand);
        Assert.Equal(1_000.0, Tuning.Gate.CanonicalRange);
        // The two-body integration steps + the boundary search's resolution.
        Assert.Equal(0.25, Tuning.Gate.InterceptDt);
        Assert.Equal(0.5, Tuning.Gate.CoastDt);
        Assert.Equal(8, Tuning.Gate.ScanPoints);
    }

    [Fact]
    public void The_Pilot_Values_Are_The_PreB3_Values()
    {
        Assert.Equal(15.0, Tuning.Pilot.PostLaunchCrankDuration); // T2.1c
    }
}

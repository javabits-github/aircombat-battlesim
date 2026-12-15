using AirCombat.Core.EW;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the P1 track-filter law (the pilot-smoothing retune) arithmetically, by hand:
/// the dt-aware first-order gains of <see cref="Track"/> - the time constants are the
/// model, so each fix closes <c>gap/(τ+gap)</c> of its innovation, at any fix cadence.
/// Three pins: the sensor defaults at the 0.1 s tick cadence (<see cref="Tuning.Tracking"/>),
/// the EW passive-estimate trackers' translated constants reproducing the pre-P1 per-update
/// gains exactly, and the cadence-awareness itself (a bigger gap closes proportionally
/// more - the pre-P1 fixed gains did not). The behavioral consequence rides the twitch
/// meter's ceilings and the golden; these are the direct arithmetic pins.
/// </summary>
public class TrackFilterTests
{
    [Fact]
    public void The_Sensor_Defaults_Close_The_Innovation_By_The_Time_Constant_Law()
    {
        // Two fixes, gap 0.1 s: the first fix pins the position (velocity zero - the
        // first-fix branch, unchanged by P1); the second closes gap/(τ+gap) of the
        // innovation - position 0.1/(0.4+0.1) = 0.2, velocity 0.1/(1.5+0.1) = 0.0625
        // of the innovation-derived velocity (100 m / 0.1 s = 1000 m/s).
        var track = new Track();
        track.Update(new Vec3(0, 0, 0), 0.0);
        track.Update(new Vec3(100, 0, 0), 0.1);

        Assert.Equal(20.0, track.Position.X, 9); // 100 * 0.2
        Assert.Equal(62.5, track.Velocity.X, 9); // 1000 * 0.0625
    }

    [Fact]
    public void The_Ew_Translated_Constants_Reproduce_The_PreP1_PerUpdate_Gains()
    {
        // The EW passive-estimate trackers (MAW/RWR) keep their pre-P1 behavior: their
        // translated time constants (ElectronicWarfareSuite) resolve to exactly the old
        // fixed gains - position 0.1/(0.1+0.1) = 0.5, velocity 0.1/(7/30+0.1) = 0.3 -
        // at the 0.1 s tick cadence the trackers actually run at.
        var track = new Track(
            ElectronicWarfareSuite.PassiveEstimatePositionTau,
            ElectronicWarfareSuite.PassiveEstimateVelocityTau);
        track.Update(new Vec3(0, 0, 0), 0.0);
        track.Update(new Vec3(100, 0, 0), 0.1);

        Assert.Equal(50.0, track.Position.X, 9); // 100 * 0.5
        Assert.Equal(300.0, track.Velocity.X, 9); // 1000 * 0.3
    }

    [Fact]
    public void The_Law_Is_DtAware_A_Bigger_Gap_Closes_Proportionally_More()
    {
        // The time constants are in seconds, not per-update: at a 0.2 s fix gap the
        // position closes 0.2/(0.4+0.2) = 1/3 of the innovation - the pre-P1 filter
        // closed a fixed 0.5 regardless of the gap, which is the cadence-dependence
        // the retune removes.
        var track = new Track();
        track.Update(new Vec3(0, 0, 0), 0.0);
        track.Update(new Vec3(300, 0, 0), 0.2);

        Assert.Equal(100.0, track.Position.X, 9); // 300 * (0.2/0.6)
    }
}

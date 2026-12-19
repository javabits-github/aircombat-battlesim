using AirCombat.Core.Weapons;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// Lever 3 (decision point 9): the seeker lock efficiency (<see cref="SeekerLock"/>) - the
/// fraction of the PN authority a seeker can command given the radial (range-rate) geometry.
/// These test the mechanism in isolation (no sim, no RNG): the radar's hard Doppler notch (the
/// lock collapses on a held perfect break), the IR's notch-resistant floor (a heat seeker keeps
/// lock the defender's beam break cannot defeat - the T4.3(d) anchor), the ramp's linearity, and
/// the sign-independence (the Doppler gate sees the range-rate <i>magnitude</i>, not its sign).
/// The thresholds are read symbolically from the registry, so the mechanism stays pinned across
/// the measure-then-pin calibration of <see cref="Tuning.Guidance.NotchClosing"/> /
/// <see cref="Tuning.Guidance.IrLockFloor"/> (the values themselves are pinned in
/// <see cref="TuningRegistryTests"/>).
/// </summary>
public class SeekerLockTests
{
    [Fact]
    public void Radar_Holds_Full_Lock_When_Closing()
    {
        // A head-on closing geometry: the range rate is large (hundreds of m/s), well above the
        // notch closing - the Doppler gate holds full lock and the PN commands in full.
        var eff = SeekerLock.Efficiency(radarGuided: true, radialVelocity: -800.0);
        Assert.Equal(1.0, eff, 9);
    }

    [Fact]
    public void Radar_Loses_Lock_At_A_Held_Perfect_Notch()
    {
        // A held perfect break: the target crosses the beam, the range rate collapses toward zero,
        // the Doppler gate loses the target - lock efficiency 0 (the PN command starves with it,
        // the right outcome for the right mechanism).
        var eff = SeekerLock.Efficiency(radarGuided: true, radialVelocity: 0.0);
        Assert.Equal(0.0, eff, 9);
    }

    [Fact]
    public void Radar_Holds_Lock_Above_The_Notch_Closing()
    {
        // At the notch closing the ramp saturates at full lock ...
        var atNotch = SeekerLock.Efficiency(radarGuided: true, radialVelocity: Tuning.Guidance.NotchClosing);
        Assert.Equal(1.0, atNotch, 9);
        // ... and a scattered notch holds it: N5's +/-15 deg reference error leaves a residual
        // closing well above the notch, so the lock holds and the PN works (the shot converts).
        var scattered = SeekerLock.Efficiency(radarGuided: true, radialVelocity: 2.0 * Tuning.Guidance.NotchClosing);
        Assert.Equal(1.0, scattered, 9);
    }

    [Fact]
    public void Radar_Lock_Ramps_Linearly_Below_The_Notch()
    {
        // Half the notch closing -> half lock; a quarter -> a quarter: the ramp is linear from 0
        // (the beam) to 1 (the closing), standing in for the lock degrading as the range rate
        // falls toward the clutter notch.
        var half = SeekerLock.Efficiency(radarGuided: true, radialVelocity: Tuning.Guidance.NotchClosing / 2.0);
        Assert.Equal(0.5, half, 9);
        var quarter = SeekerLock.Efficiency(radarGuided: true, radialVelocity: Tuning.Guidance.NotchClosing / 4.0);
        Assert.Equal(0.25, quarter, 9);
    }

    [Fact]
    public void Lock_Is_Sign_Independent_The_Doppler_Magnitude_Is_What_Matters()
    {
        // The Doppler gate measures the range-rate magnitude: a closing and a receding geometry at
        // the same range rate lock identically (the sign only says which way the range is moving).
        var closing = SeekerLock.Efficiency(radarGuided: true, radialVelocity: -60.0);
        var receding = SeekerLock.Efficiency(radarGuided: true, radialVelocity: 60.0);
        Assert.Equal(closing, receding, 9);
        Assert.Equal(60.0 / Tuning.Guidance.NotchClosing, closing, 9);
    }

    [Fact]
    public void Ir_Keeps_Residual_Lock_At_The_Beam()
    {
        // A heat seeker has no Doppler gate: at a perfect beam (range rate 0) it keeps its residual
        // lock - the gentle degradation that makes it notch-resistant. The defender's beam break
        // does not defeat it (the T4.3(d) anchor: a defender does not notch a heat seeker).
        var eff = SeekerLock.Efficiency(radarGuided: false, radialVelocity: 0.0);
        Assert.Equal(Tuning.Guidance.IrLockFloor, eff, 9);
        Assert.True(eff > 0.0, "the IR seeker must retain lock at the beam — it is notch-resistant");
    }

    [Fact]
    public void Ir_Holds_Full_Lock_When_Closing()
    {
        var eff = SeekerLock.Efficiency(radarGuided: false, radialVelocity: -800.0);
        Assert.Equal(1.0, eff, 9);
    }

    [Fact]
    public void Ir_Degrades_Only_To_Its_Floor_Never_To_Zero()
    {
        // Across the whole sub-notch band the IR efficiency never drops below its floor: the radar
        // collapses to 0 on a held notch, the IR bottoms out at IrLockFloor (never zero).
        for (double r = 0.0; r <= Tuning.Guidance.NotchClosing; r += Tuning.Guidance.NotchClosing / 10.0)
        {
            var eff = SeekerLock.Efficiency(radarGuided: false, radialVelocity: r);
            Assert.InRange(eff, Tuning.Guidance.IrLockFloor, 1.0);
        }
    }

    [Fact]
    public void Radar_And_Ir_Differ_Exactly_At_The_Beam()
    {
        // The radar-vs-IR distinction the model exists to draw: at a held perfect notch the radar
        // seeker's lock is gone (0) while the IR seeker keeps its floor - the gap T4.3(d) anchors
        // and the uniform BeamAuthorityFloor had flattened.
        var radar = SeekerLock.Efficiency(radarGuided: true, radialVelocity: 0.0);
        var ir = SeekerLock.Efficiency(radarGuided: false, radialVelocity: 0.0);
        Assert.Equal(0.0, radar, 9);
        Assert.True(ir > radar, "the IR seeker must retain more lock than the notched radar seeker");
    }
}
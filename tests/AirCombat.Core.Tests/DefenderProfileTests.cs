using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the shared defender evasion policy card (<see cref="DefenderProfile"/>, B1).
/// The card exists because the no-escape gate's two-body defender model and the live BFM
/// each carried their own copy of the same evasion numbers and the sync was enforced by
/// comments only (T4.3(d) had to update both sides by hand). These tests pin the card's
/// values against their sources - the maneuver duration caps, the squadron combat
/// altitude - and against the historical hard-bank formula, so a one-sided edit fails
/// here in the fast suite instead of drifting until the next golden run. The behavioral
/// net (both consumers still fly the same policy) is the gate-vs-live cross-check in
/// <see cref="DefenderPolicyCrossCheckTests"/>.
/// </summary>
public class DefenderProfileTests
{
    [Fact]
    public void The_Card_Carries_The_Historical_Values()
    {
        // The pre-B1 constants, verbatim: any change to the card is a deliberate model
        // change (re-pin the cross-check baseline, re-run the validation matrix).
        Assert.Equal(3.0, DefenderProfile.BreakDuration);
        Assert.Equal(6.0, DefenderProfile.NotchDuration);
        Assert.Equal(80.0, DefenderProfile.BreakClimb);
        Assert.Equal(3_000.0, DefenderProfile.BreakClimbAltitude);
        Assert.Equal(150.0, DefenderProfile.MaxClimb);
        Assert.Equal(5_000.0, DefenderProfile.CombatAltitudeFloor);
        Assert.Equal(1.8, DefenderProfile.HardGFactor);
        Assert.Equal(13.0, DefenderProfile.StructuralGCap);
    }

    [Fact]
    public void Phase_Timing_Comes_From_The_Maneuver_Caps()
    {
        // Single source: the card's phase durations are the maneuver safety caps, not
        // private copies (the drift B1 removes).
        Assert.Equal(Maneuvers.Duration(ManeuverKind.Break), DefenderProfile.BreakDuration);
        Assert.Equal(Maneuvers.Duration(ManeuverKind.Notch), DefenderProfile.NotchDuration);
    }

    [Fact]
    public void The_Altitude_Floor_Is_The_Squadron_Default()
    {
        // The gate mirrors the live combat-altitude hold with the default floor (it does
        // not know the target's squadron); the live hold reads the squadron's own value.
        Assert.Equal(Squadron.DefaultCombatAltitude, DefenderProfile.CombatAltitudeFloor);
    }

    [Fact]
    public void The_Break_Law_Reads_The_Card()
    {
        // Live side: the Break law's climb switch is the card's threshold and magnitude -
        // a dive above BreakClimbAltitude, a climb below it (the pre-B1 3 km / +/-80 rule).
        var high = NewAircraft(new Vec3(0, 0, 8_000));
        var low = NewAircraft(new Vec3(0, 0, 2_000));
        var sHigh = BfmState.Of(high, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        var sLow = BfmState.Of(low, new Vec3(5_000, 0, 2_000), new Vec3(0, -300, 0));

        Assert.Equal(-DefenderProfile.BreakClimb, BfmController.Commands(high, sHigh, ManeuverKind.Break).Climb, 6);
        Assert.Equal(DefenderProfile.BreakClimb, BfmController.Commands(low, sLow, ManeuverKind.Break).Climb, 6);

        // The controller's climb authority is the card's authority.
        Assert.Equal(DefenderProfile.MaxClimb, BfmController.MaxClimb);
    }

    [Fact]
    public void The_Hard_Bank_Skeleton_Is_Preserved()
    {
        // Formula pin: the profile's hard-bank turn rate must equal the historical
        // closed form (transient bank = acos(1/n) at n = min(maxG x 1.8, 13 g), floored
        // at 1.01 g; rate = g*tan(bank)/v with v floored at 1 m/s) - the extraction
        // moved the formula, it must not have changed it.
        foreach (var (v, g) in new[] { (150.0, 7.0), (300.0, 9.0), (500.0, 8.0), (50.0, 5.0) })
        {
            var hardG = Math.Min(g * 1.8, 13.0);
            var bank = Math.Acos(1.0 / Math.Max(1.01, hardG));
            var expected = FlightModel.G * Math.Tan(bank) / Math.Max(1.0, v);
            Assert.Equal(expected, DefenderProfile.HardBankTurnRate(v, g), 12);
        }
    }

    [Fact]
    public void The_Gate_Defender_Rate_Uses_The_Skeleton_At_The_Representative_G()
    {
        // Gate side: DefenderTurnRate is the same skeleton at the gate's representative
        // sustained G limit (DefenderMaxG) - the number the gate's break-vs-dive (F-pole)
        // decision compares against the missile's turn rate.
        foreach (var v in new[] { 150.0, 300.0, 500.0 })
        {
            var hardG = Math.Min(MissileKinematics.DefenderMaxG * 1.8, 13.0);
            var bank = Math.Acos(1.0 / Math.Max(1.01, hardG));
            var expected = FlightModel.G * Math.Tan(bank) / v;
            Assert.Equal(expected, MissileKinematics.DefenderTurnRate(v), 12);
            Assert.Equal(DefenderProfile.HardBankTurnRate(v, MissileKinematics.DefenderMaxG),
                MissileKinematics.DefenderTurnRate(v), 12);
        }
    }

    /// <summary>A conventional jet at <paramref name="pos"/> (the BfmControllerTests fixture).</summary>
    private static Aircraft NewAircraft(Vec3 pos) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Speed = 300,
        Fuel = 3_000,
        Integrity = 1.0,
        EngineOn = true,
    };
}
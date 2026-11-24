using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the data-driven combat-maneuver library (<see cref="Maneuvers"/>). Each
/// maneuver is a timed profile of control commands; these tests pin the *shape* of each
/// profile — offensive maneuvers drive at the target at full power, defensive ones break
/// away, yo-yos convert energy, loops trace a climb sine-wave, roll-based ones actually
/// roll — so a regression in a profile is caught directly rather than only as a weak
/// signal in the full-battle smoke test.
/// </summary>
public class ManeuverTests
{
    /// <summary>A Fencer at the map center, facing north, at a controllable speed.</summary>
    private static Aircraft NewAircraft(double alt = 8_000) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = TestData.Fencer(),
        Loadout = new Loadout(),
        Pos = new Vec3(20_000, 20_000, alt),
        Heading = 0,
        Speed = 300,
        Throttle = 1.0,
        Fuel = 3_000,
        Integrity = 1.0,
        EngineOn = true,
    };

    /// <summary>A reference 5 km due north of the aircraft (straight ahead).</summary>
    private static Vec3 RefNorth => new(20_000, 25_000, 8_000);

    // --- Library-wide invariants ---------------------------------------------------

    [Fact]
    public void Every_Maneuver_Has_A_Positive_Duration()
    {
        foreach (var kind in Enum.GetValues<ManeuverKind>())
        {
            if (kind == ManeuverKind.None)
            {
                Assert.Equal(0.0, Maneuvers.Duration(kind));
                continue;
            }
            Assert.True(Maneuvers.Duration(kind) > 0, $"{kind} should have a positive duration");
        }
    }

    [Fact]
    public void Turn_Rates_Are_Clamped_To_The_Physical_Limit()
    {
        var a = NewAircraft();
        foreach (var kind in Enum.GetValues<ManeuverKind>())
        {
            if (kind == ManeuverKind.None) continue;
            var cmds = Maneuvers.Commands(kind, a, 0.5, RefNorth);
            Assert.True(Math.Abs(cmds.Turn) <= 2.2 + 1e-9,
                $"{kind} commands {cmds.Turn:F2} rad/s, beyond the 2.2 rad/s limit");
        }
    }

    [Fact]
    public void Commands_Are_Deterministic()
    {
        var a = NewAircraft();
        var c1 = Maneuvers.Commands(ManeuverKind.Immelmann, a, 0.37, RefNorth);
        var c2 = Maneuvers.Commands(ManeuverKind.Immelmann, a, 0.37, RefNorth);
        Assert.Equal(c1.Turn, c2.Turn);
        Assert.Equal(c1.Climb, c2.Climb);
        Assert.Equal(c1.Roll, c2.Roll);
        Assert.Equal(c1.Throttle, c2.Throttle);
        Assert.Equal(c1.Afterburner, c2.Afterburner);
    }

    // --- Classification (scope × purpose) ------------------------------------------
    // Every tactic has an explicit (scope × purpose) class: element tactics (two or more
    // aircraft, each taking a role) vs solo, and offensive / defensive / energy /
    // repositioning. The selection logic relies on this to offer an element tactic only
    // when a live mate is in the right context.

    [Theory]
    [InlineData(ManeuverKind.CombatSpread, ManeuverScope.Element, ManeuverPurpose.Offensive)]
    [InlineData(ManeuverKind.Sandwich, ManeuverScope.Element, ManeuverPurpose.Offensive)]
    [InlineData(ManeuverKind.OffensiveSplit, ManeuverScope.Element, ManeuverPurpose.Offensive)]
    [InlineData(ManeuverKind.Pincer, ManeuverScope.Element, ManeuverPurpose.Offensive)]
    [InlineData(ManeuverKind.DefensiveSplit, ManeuverScope.Element, ManeuverPurpose.Defensive)]
    [InlineData(ManeuverKind.ThachWeave, ManeuverScope.Element, ManeuverPurpose.Defensive)]
    [InlineData(ManeuverKind.Break, ManeuverScope.Solo, ManeuverPurpose.Defensive)]
    [InlineData(ManeuverKind.Scissors, ManeuverScope.Solo, ManeuverPurpose.Defensive)]
    [InlineData(ManeuverKind.LagDisplacementRoll, ManeuverScope.Solo, ManeuverPurpose.Defensive)]
    [InlineData(ManeuverKind.LowYoYo, ManeuverScope.Solo, ManeuverPurpose.Energy)]
    [InlineData(ManeuverKind.HighYoYo, ManeuverScope.Solo, ManeuverPurpose.Energy)]
    [InlineData(ManeuverKind.UnloadedExtension, ManeuverScope.Solo, ManeuverPurpose.Energy)]
    [InlineData(ManeuverKind.Immelmann, ManeuverScope.Solo, ManeuverPurpose.Repositioning)]
    [InlineData(ManeuverKind.SplitS, ManeuverScope.Solo, ManeuverPurpose.Repositioning)]
    [InlineData(ManeuverKind.HighGBarrelRoll, ManeuverScope.Solo, ManeuverPurpose.Repositioning)]
    public void Tactics_Are_Classified_By_Scope_And_Purpose(
        ManeuverKind kind, ManeuverScope expectedScope, ManeuverPurpose expectedPurpose)
    {
        Assert.Equal(expectedScope, Maneuvers.Scope(kind));
        Assert.Equal(expectedPurpose, Maneuvers.Purpose(kind));
    }

    // --- Direction: toward vs away ---------------------------------------------------

    [Theory]
    [InlineData(ManeuverKind.BarrelRollAttack)]
    [InlineData(ManeuverKind.HighSideGunsPass)]
    [InlineData(ManeuverKind.Sandwich)]
    [InlineData(ManeuverKind.Immelmann)]
    [InlineData(ManeuverKind.Wingover)]
    [InlineData(ManeuverKind.HighGBarrelRoll)]
    public void Offensive_And_Repositioning_Maneuvers_Turn_Toward_The_Reference(ManeuverKind kind)
    {
        var cmds = Maneuvers.Commands(kind, NewAircraft(), 0.5, RefNorth);
        Assert.True(cmds.Turn > 0, $"{kind} should turn toward the reference, got {cmds.Turn:F2}");
    }

    [Theory]
    [InlineData(ManeuverKind.CombatSpread)]
    [InlineData(ManeuverKind.DefensiveSplit)]
    [InlineData(ManeuverKind.Break)]
    [InlineData(ManeuverKind.GunsDefense)]
    [InlineData(ManeuverKind.DefensiveSpiral)]
    [InlineData(ManeuverKind.SplitS)]
    public void Defensive_Maneuvers_Turn_Away_From_The_Threat(ManeuverKind kind)
    {
        var cmds = Maneuvers.Commands(kind, NewAircraft(), 0.5, RefNorth);
        Assert.True(cmds.Turn < 0, $"{kind} should turn away from the threat, got {cmds.Turn:F2}");
    }

    [Fact]
    public void Scissors_Families_Alternate_Turn_Direction()
    {
        var a = NewAircraft();
        foreach (var kind in new[] { ManeuverKind.Scissors, ManeuverKind.FlatScissors, ManeuverKind.RollingScissors })
        {
            var first = Maneuvers.Commands(kind, a, 0.25, RefNorth);
            var second = Maneuvers.Commands(kind, a, 0.75, RefNorth);
            Assert.True(first.Turn < 0 && second.Turn > 0,
                $"{kind} should reverse turn direction between halves ({first.Turn:F2} -> {second.Turn:F2})");
        }
    }

    // --- Power -----------------------------------------------------------------------

    [Theory]
    [InlineData(ManeuverKind.CombatSpread)]
    [InlineData(ManeuverKind.BarrelRollAttack)]
    [InlineData(ManeuverKind.HighSideGunsPass)]
    [InlineData(ManeuverKind.Sandwich)]
    public void Offensive_Maneuvers_Fly_At_Full_Power(ManeuverKind kind)
    {
        var cmds = Maneuvers.Commands(kind, NewAircraft(), 0.5, RefNorth);
        Assert.True(cmds.Afterburner && cmds.Throttle >= 1.0,
            $"{kind} should fly at full power with afterburners");
    }

    [Theory]
    [InlineData(ManeuverKind.DefensiveSpiral)]
    [InlineData(ManeuverKind.Scissors)]
    [InlineData(ManeuverKind.FlatScissors)]
    [InlineData(ManeuverKind.RollingScissors)]
    [InlineData(ManeuverKind.Pitchback)]
    public void Energy_Bleed_Maneuvers_Fly_At_Reduced_Power(ManeuverKind kind)
    {
        var cmds = Maneuvers.Commands(kind, NewAircraft(), 0.5, RefNorth);
        Assert.False(cmds.Afterburner, $"{kind} should not use afterburner");
        Assert.True(cmds.Throttle < 1.0, $"{kind} should fly at reduced throttle");
    }

    // --- Roll channel ------------------------------------------------------------------

    [Theory]
    [InlineData(ManeuverKind.BarrelRollAttack)]
    [InlineData(ManeuverKind.Immelmann)]
    [InlineData(ManeuverKind.SplitS)]
    [InlineData(ManeuverKind.Wingover)]
    [InlineData(ManeuverKind.RollingScissors)]
    [InlineData(ManeuverKind.LagDisplacementRoll)]
    [InlineData(ManeuverKind.HighGBarrelRoll)]
    public void Roll_Based_Maneuvers_Use_The_Roll_Channel(ManeuverKind kind)
    {
        var cmds = Maneuvers.Commands(kind, NewAircraft(), 0.5, RefNorth);
        Assert.True(Math.Abs(cmds.Roll) > 0.4, $"{kind} should command a roll, got {cmds.Roll:F2}");
    }

    // --- Energy management ---------------------------------------------------------------

    [Fact]
    public void LowYoYo_Dives_Then_Pulls_Up()
    {
        var a = NewAircraft();
        var dive = Maneuvers.Commands(ManeuverKind.LowYoYo, a, 0.25, null);
        var climb = Maneuvers.Commands(ManeuverKind.LowYoYo, a, 0.75, null);
        Assert.True(dive.Climb < 0 && climb.Climb > 0,
            $"Low yo-yo should dive then climb ({dive.Climb:F0} -> {climb.Climb:F0})");
    }

    [Fact]
    public void HighYoYo_Climbs_Then_Dives()
    {
        var a = NewAircraft();
        var climb = Maneuvers.Commands(ManeuverKind.HighYoYo, a, 0.25, null);
        var dive = Maneuvers.Commands(ManeuverKind.HighYoYo, a, 0.75, null);
        Assert.True(climb.Climb > 0 && dive.Climb < 0,
            $"High yo-yo should climb then dive ({climb.Climb:F0} -> {dive.Climb:F0})");
    }

    [Fact]
    public void UnloadedExtension_Dives_At_Full_Power()
    {
        var cmds = Maneuvers.Commands(ManeuverKind.UnloadedExtension, NewAircraft(), 0.5, null);
        Assert.True(cmds.Climb < 0 && cmds.Afterburner,
            $"Unloaded extension should dive at full power (climb {cmds.Climb:F0}, AB {cmds.Afterburner})");
    }

    // --- Loops ---------------------------------------------------------------------------

    [Fact]
    public void Immelmann_Claims_Altitude_Over_Its_Arc()
    {
        var a = NewAircraft();
        var mid = Maneuvers.Commands(ManeuverKind.Immelmann, a, 0.5, RefNorth);
        var end = Maneuvers.Commands(ManeuverKind.Immelmann, a, 1.0, RefNorth);
        Assert.True(mid.Climb > 100, $"Immelmann should be climbing hard mid-arc, got {mid.Climb:F0}");
        Assert.True(Math.Abs(end.Climb) < 1, $"Immelmann should level out at the top, got {end.Climb:F2}");
    }

    [Fact]
    public void SplitS_Dives_Over_Its_Arc()
    {
        var a = NewAircraft();
        var mid = Maneuvers.Commands(ManeuverKind.SplitS, a, 0.5, RefNorth);
        var end = Maneuvers.Commands(ManeuverKind.SplitS, a, 1.0, RefNorth);
        Assert.True(mid.Climb < -100, $"Split S should be diving hard mid-arc, got {mid.Climb:F0}");
        Assert.True(Math.Abs(end.Climb) < 1, $"Split S should level out at the bottom, got {end.Climb:F2}");
    }

    [Fact]
    public void Wingover_Traces_A_Full_Loop()
    {
        var a = NewAircraft();
        var up = Maneuvers.Commands(ManeuverKind.Wingover, a, 0.25, RefNorth);
        var down = Maneuvers.Commands(ManeuverKind.Wingover, a, 0.75, RefNorth);
        Assert.True(up.Climb > 100 && down.Climb < -100,
            $"Wingover should climb then dive over the loop ({up.Climb:F0} -> {down.Climb:F0})");
    }

    // --- Situation-dependent profiles ------------------------------------------------------

    [Fact]
    public void Break_Pops_Up_From_Low_Altitude_And_Dives_From_High()
    {
        var low = Maneuvers.Commands(ManeuverKind.Break, NewAircraft(alt: 1_000), 0.5, RefNorth);
        var high = Maneuvers.Commands(ManeuverKind.Break, NewAircraft(alt: 10_000), 0.5, RefNorth);
        Assert.True(low.Climb > 0, $"Break from low altitude should climb, got {low.Climb:F0}");
        Assert.True(high.Climb < 0, $"Break from high altitude should dive, got {high.Climb:F0}");
    }

    [Fact]
    public void GunsDefense_Claims_Altitude_Out_Of_The_Guns_Envelope()
    {
        var cmds = Maneuvers.Commands(ManeuverKind.GunsDefense, NewAircraft(), 0.5, RefNorth);
        Assert.True(cmds.Climb > 0, $"Guns defense should climb, got {cmds.Climb:F0}");
    }

    [Fact]
    public void Sandwich_Sides_Diverge_Vertically()
    {
        var a = NewAircraft();
        var high = Maneuvers.Commands(ManeuverKind.Sandwich, a, 0.5, RefNorth, side: 1);
        var low = Maneuvers.Commands(ManeuverKind.Sandwich, a, 0.5, RefNorth, side: -1);
        Assert.True(high.Climb > 0 && low.Climb < 0,
            $"Sandwich sides should diverge vertically ({high.Climb:F0} vs {low.Climb:F0})");
    }

    // --- Element tactics (coordinated, role-based) ---------------------------------
    // The element tactics take a side (+1 / -1) so the aircraft of the element act in
    // opposite directions. These pin that the roles diverge (separate) as intended.

    [Fact]
    public void CombatSpread_Sides_Break_In_Opposite_Directions()
    {
        var a = NewAircraft();
        var right = Maneuvers.Commands(ManeuverKind.CombatSpread, a, 0.5, RefNorth, side: 1);
        var left = Maneuvers.Commands(ManeuverKind.CombatSpread, a, 0.5, RefNorth, side: -1);
        Assert.True(right.Turn > 0 && left.Turn < 0,
            $"the element should break in opposite directions ({right.Turn:F2} / {left.Turn:F2})");
    }

    [Fact]
    public void DefensiveSplit_Sides_Split_In_Opposite_Directions()
    {
        var a = NewAircraft();
        var right = Maneuvers.Commands(ManeuverKind.DefensiveSplit, a, 0.5, RefNorth, side: 1);
        var left = Maneuvers.Commands(ManeuverKind.DefensiveSplit, a, 0.5, RefNorth, side: -1);
        Assert.True(right.Turn > 0 && left.Turn < 0,
            $"the element should split in opposite directions ({right.Turn:F2} / {left.Turn:F2})");
    }

    [Fact]
    public void OffensiveSplit_Front_Drives_Flank_Swings_Wide_Then_Both_Converge()
    {
        var a = NewAircraft();
        var front1 = Maneuvers.Commands(ManeuverKind.OffensiveSplit, a, 0.25, RefNorth, side: 1);
        var flank1 = Maneuvers.Commands(ManeuverKind.OffensiveSplit, a, 0.25, RefNorth, side: -1);
        var front2 = Maneuvers.Commands(ManeuverKind.OffensiveSplit, a, 0.75, RefNorth, side: 1);
        var flank2 = Maneuvers.Commands(ManeuverKind.OffensiveSplit, a, 0.75, RefNorth, side: -1);
        Assert.True(front1.Turn > 0, $"the front should drive at the target in phase 1, got {front1.Turn:F2}");
        Assert.True(flank1.Turn < 0, $"the flank should swing wide in phase 1, got {flank1.Turn:F2}");
        Assert.True(front2.Turn > 0 && flank2.Turn > 0,
            $"both should converge on the target in phase 2 ({front2.Turn:F2} / {flank2.Turn:F2})");
    }

    [Fact]
    public void Pincer_Swings_To_Opposite_Flanks_Then_Converges()
    {
        var a = NewAircraft();
        var right1 = Maneuvers.Commands(ManeuverKind.Pincer, a, 0.25, RefNorth, side: 1);
        var left1 = Maneuvers.Commands(ManeuverKind.Pincer, a, 0.25, RefNorth, side: -1);
        var right2 = Maneuvers.Commands(ManeuverKind.Pincer, a, 0.75, RefNorth, side: 1);
        var left2 = Maneuvers.Commands(ManeuverKind.Pincer, a, 0.75, RefNorth, side: -1);
        Assert.True(right1.Turn > 0 && left1.Turn < 0,
            $"phase 1 should swing to opposite flanks ({right1.Turn:F2} / {left1.Turn:F2})");
        Assert.True(right2.Turn > 0 && left2.Turn > 0,
            $"phase 2 should converge on the target ({right2.Turn:F2} / {left2.Turn:F2})");
    }

    [Fact]
    public void ThachWeave_Breaker_Breaks_Straight_Flies_On_Then_Attacks()
    {
        var a = NewAircraft();
        var breaker1 = Maneuvers.Commands(ManeuverKind.ThachWeave, a, 0.25, RefNorth, side: 1);
        var straight1 = Maneuvers.Commands(ManeuverKind.ThachWeave, a, 0.25, RefNorth, side: -1);
        var breaker2 = Maneuvers.Commands(ManeuverKind.ThachWeave, a, 0.75, RefNorth, side: 1);
        var straight2 = Maneuvers.Commands(ManeuverKind.ThachWeave, a, 0.75, RefNorth, side: -1);
        Assert.True(breaker1.Turn < 0 && breaker1.Climb > 0,
            $"the breaker should break away and climb in phase 1 (turn {breaker1.Turn:F2}, climb {breaker1.Climb:F0})");
        Assert.True(Math.Abs(straight1.Turn) < 1e-9, "the straight should fly on (wings level) in phase 1");
        Assert.True(Math.Abs(breaker2.Turn) < 1e-9, "the breaker should level out (wings level) in phase 2");
        Assert.False(breaker2.Afterburner, "the breaker should be at part power in phase 2");
        Assert.True(straight2.Turn > 0, $"the straight should attack from behind in phase 2, got {straight2.Turn:F2}");
    }
}

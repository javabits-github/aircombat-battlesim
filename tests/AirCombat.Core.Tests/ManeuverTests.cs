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
}

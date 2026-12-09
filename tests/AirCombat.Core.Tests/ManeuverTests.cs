using AirCombat.Core.AI;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the combat-maneuver metadata (<see cref="Maneuvers"/>). The closed-loop BFM
/// (T2.5) computes each maneuver's commands from the live engagement geometry/energy, so
/// the old fixed-duration profiles are retired (their shape is now pinned by the
/// <see cref="BfmControllerTests"/> against the guidance laws). What survives in
/// <see cref="Maneuvers"/> is the per-kind metadata — the duration (now a safety cap) and
/// the scope × purpose classification the selection logic relies on — and these tests pin
/// that metadata.
/// </summary>
public class ManeuverTests
{
    // --- Library-wide invariants ---------------------------------------------------

    [Fact]
    public void Every_Maneuver_Has_A_Positive_Duration_Cap()
    {
        foreach (var kind in Enum.GetValues<ManeuverKind>())
        {
            if (kind == ManeuverKind.None)
            {
                Assert.Equal(0.0, Maneuvers.Duration(kind));
                continue;
            }
            Assert.True(Maneuvers.Duration(kind) > 0, $"{kind} should have a positive safety cap");
        }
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
    [InlineData(ManeuverKind.Notch, ManeuverScope.Solo, ManeuverPurpose.Defensive)]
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
}

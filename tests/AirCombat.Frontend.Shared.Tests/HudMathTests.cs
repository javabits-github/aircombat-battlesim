using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The HUD v1's pure geometry (<c>frontend-shared-core.md</c> section HUD v1 spec): the heading
/// convention (0 = north, clockwise), the scope projection (heading-up, nose up), the
/// auto-range ladder, the tape ticks, and the horizon / gunsight angles. Both frontends'
/// HUDs tick, range, and place identically because of these functions.
/// </summary>
public class HudMathTests
{
    // --- Headings ---------------------------------------------------------------------------

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(Math.PI / 2, 90.0)]  // east
    [InlineData(Math.PI, 180.0)]     // south
    [InlineData(-Math.PI / 2, 270.0)] // west
    [InlineData(2 * Math.PI + 0.1, 0.1 * HudMath.DegPerRad)] // wrapped
    [InlineData(-0.1, 360.0 - 0.1 * HudMath.DegPerRad)]      // negative wraps up
    public void HeadingDeg_IsZeroTo360_ClockwiseFromNorth(double rad, double expectedDeg) =>
        Assert.Equal(expectedDeg, HudMath.HeadingDeg(rad), 9);

    [Fact]
    public void BearingDeg_FromTheOrigin_FollowsTheSimConvention()
    {
        var from = new Vec3(0, 0, 0);
        Assert.Equal(0.0, HudMath.BearingDeg(from, new Vec3(0, 100, 0)), 9);   // north
        Assert.Equal(90.0, HudMath.BearingDeg(from, new Vec3(100, 0, 0)), 9);  // east
        Assert.Equal(180.0, HudMath.BearingDeg(from, new Vec3(0, -100, 0)), 9); // south
        Assert.Equal(270.0, HudMath.BearingDeg(from, new Vec3(-100, 0, 0)), 9); // west
    }

    [Fact]
    public void RelativeBearingDeg_IsMeasuredFromTheNose()
    {
        var headingEast = Math.PI / 2; // 90°

        // A contact dead ahead (east) reads 0; right (south) reads +90; left (north) reads -90.
        Assert.Equal(0.0, HudMath.RelativeBearingDeg(headingEast, 90.0), 9);
        Assert.Equal(90.0, HudMath.RelativeBearingDeg(headingEast, 180.0), 9);
        Assert.Equal(-90.0, HudMath.RelativeBearingDeg(headingEast, 0.0), 9);

        // The wrap: a contact 20° left of a 10° heading reads -20, not +340.
        Assert.Equal(-20.0, HudMath.RelativeBearingDeg(10.0 * HudMath.RadPerDeg, 350.0), 9);
    }

    [Theory]
    [InlineData(350.0, 10.0, 20.0)]  // 10° is 20° right of 350°
    [InlineData(10.0, 350.0, -20.0)] // 350° is 20° left of 10°
    [InlineData(0.0, 180.0, 180.0)]  // antipodal reads +180
    [InlineData(45.0, 45.0, 0.0)]
    public void CompassDeltaDeg_IsTheShortestWayRound(double from, double to, double expected) =>
        Assert.Equal(expected, HudMath.CompassDeltaDeg(from, to), 9);

    // --- The radar scope --------------------------------------------------------------------

    [Fact]
    public void ProjectToScope_IsHeadingUp_NoseUp()
    {
        // Dead ahead (half range): the top of the scope.
        var ahead = HudMath.ProjectToScope(5_000, 0.0, 10_000);
        Assert.Equal(0.0, ahead.X, 9);
        Assert.Equal(-0.5, ahead.Y, 9);
        Assert.False(ahead.Out);

        // On the nose's right: the right of the scope.
        var right = HudMath.ProjectToScope(5_000, 90.0, 10_000);
        Assert.Equal(0.5, right.X, 9);
        Assert.Equal(0.0, right.Y, 9);

        // Dead astern: the bottom.
        var astern = HudMath.ProjectToScope(5_000, 180.0, 10_000);
        Assert.Equal(0.0, astern.X, 9);
        Assert.Equal(0.5, astern.Y, 9);

        // On the nose's left: the left of the scope.
        var left = HudMath.ProjectToScope(5_000, -90.0, 10_000);
        Assert.Equal(-0.5, left.X, 9);
        Assert.Equal(0.0, left.Y, 9);
    }

    [Fact]
    public void ProjectToScope_BeyondRange_ClampsToTheRim()
    {
        var far = HudMath.ProjectToScope(30_000, 45.0, 10_000);

        Assert.True(far.Out);
        Assert.Equal(3.0, far.NormalizedRange, 9); // the true ratio rides along ...
        Assert.Equal(1.0, Math.Sqrt(far.X * far.X + far.Y * far.Y), 9); // ... the position clamps to the rim
    }

    [Theory]
    [InlineData(0.0, 10_000.0)]      // an empty picture still ranges (never dark)
    [InlineData(8_000.0, 10_000.0)]  // within the base step
    [InlineData(15_000.0, 20_000.0)] // steps to the next rung
    [InlineData(95_000.0, 100_000.0)]
    [InlineData(500_000.0, 400_000.0)] // beyond the ladder: the top rung
    public void PickScopeRangeM_WalksTheLadder(double furthestM, double expectedM) =>
        Assert.Equal(expectedM, HudMath.PickScopeRangeM(furthestM), 9);

    // --- The tapes --------------------------------------------------------------------------

    [Fact]
    public void TapeTicks_ListsTheMultiplesInRange()
    {
        var ticks = HudMath.TapeTicks(10_000, 500, 100);

        Assert.Equal(new double[] { 9_500, 9_600, 9_700, 9_800, 9_900, 10_000, 10_100, 10_200, 10_300, 10_400, 10_500 }, ticks);
    }

    [Fact]
    public void TapeTicks_OffCenter_CoversTheWindow()
    {
        var ticks = HudMath.TapeTicks(2_350, 200, 100);

        Assert.Equal(new double[] { 2_200, 2_300, 2_400, 2_500 }, ticks);
    }

    [Theory]
    [InlineData(0.0)]   // a zero step would divide by zero
    [InlineData(-50.0)] // a negative step is nonsense
    public void TapeTicks_DegenerateStep_YieldsNothing(double step) =>
        Assert.Empty(HudMath.TapeTicks(1_000, 100, step));

    [Fact]
    public void TapeTicks_UnreasonablyFine_YieldsNothing() =>
        // The misuse guard: a window finer than 512 ticks is a bug, not a tape.
        Assert.Empty(HudMath.TapeTicks(0, 1_000_000, 1));

    // --- The horizon / gunsight angles -------------------------------------------------------

    [Theory]
    [InlineData(0.0, 100.0, 0.0)]   // level
    [InlineData(100.0, 100.0, 45.0)] // climb = speed -> 45°
    [InlineData(0.0, 0.0, 0.0)]     // the zero-speed edge reads 0, never spikes
    [InlineData(-50.0, 100.0, -26.565051177)]
    public void PitchDeg_IsClimbAgainstSpeed(double climb, double speed, double expected) =>
        Assert.Equal(expected, HudMath.PitchDeg(climb, speed), 6);

    [Fact]
    public void ElevationDeg_IsAboveOrBelow()
    {
        var from = new Vec3(0, 0, 0);

        // 45°: the rise equals the horizontal run.
        Assert.Equal(45.0, HudMath.ElevationDeg(from, new Vec3(60, 80, 100)), 9);

        // Straight up / straight down: the vertical edge.
        Assert.Equal(90.0, HudMath.ElevationDeg(from, new Vec3(0, 0, 100)), 9);
        Assert.Equal(-90.0, HudMath.ElevationDeg(from, new Vec3(0, 0, -100)), 9);
    }
}

using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The second-screen planning rule (W5): which display takes the HUD (the primary), which takes
/// the 3D view (the largest non-primary), and the spanning window's bounds - pure geometry over
/// the reported topology, the decisions the Windows glue (and any future iOS bridge) applies.
/// </summary>
public class TvLayoutTests
{
    private static readonly DisplayInfo Primary = new("\\\\.\\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), true);
    private static readonly DisplayInfo TvRight = new("\\\\.\\DISPLAY2", new LayoutRect(1920, 0, 1920, 1080), false);
    private static readonly DisplayInfo TvLeft = new("\\\\.\\DISPLAY3", new LayoutRect(-1920, 0, 1920, 1080), false);

    // --- The planning rule ----------------------------------------------------------------------------

    [Fact]
    public void Plan_SingleDisplay_ReturnsNull_TheSplitNeedsASecondDisplay()
    {
        Assert.Null(TvLayout.Plan([Primary]));
        Assert.Null(TvLayout.Plan([]));
    }

    [Fact]
    public void Plan_TwoDisplays_HudOnPrimary_ViewOnTheTv()
    {
        var layout = TvLayout.Plan([Primary, TvRight]);

        Assert.NotNull(layout);
        Assert.Equal(Primary.Bounds, layout!.HudRegion);
        Assert.Equal(TvRight.Bounds, layout.ViewRegion);
    }

    [Fact]
    public void Plan_ListOrderDoesNotMatter_ThePrimaryIsFoundWhereverItSits()
    {
        // The OS does not guarantee the primary is first in the enumeration.
        var layout = TvLayout.Plan([TvRight, Primary]);

        Assert.NotNull(layout);
        Assert.Equal(Primary.Bounds, layout!.HudRegion);
        Assert.Equal(TvRight.Bounds, layout.ViewRegion);
    }

    [Fact]
    public void Plan_LargestSecondaryDisplayWins_TheTvIsTheBiggestScreen()
    {
        var smallSecondary = new DisplayInfo("\\\\.\\DISPLAY2", new LayoutRect(0, 1080, 1280, 720), false); // a laptop panel
        var bigTv = new DisplayInfo("\\\\.\\DISPLAY3", new LayoutRect(1280, 0, 3840, 2160), false);          // a 4K TV

        var layout = TvLayout.Plan([Primary, smallSecondary, bigTv]);

        Assert.NotNull(layout);
        Assert.Equal(bigTv.Bounds, layout!.ViewRegion);
        Assert.Equal(Primary.Bounds, layout.HudRegion);
    }

    [Fact]
    public void Plan_TiesBetweenSecondaries_FallToTheFirstInListOrder()
    {
        var first = new DisplayInfo("\\\\.\\DISPLAY2", new LayoutRect(1920, 0, 1920, 1080), false);
        var second = new DisplayInfo("\\\\.\\DISPLAY3", new LayoutRect(0, 1080, 1920, 1080), false); // same area

        var layout = TvLayout.Plan([Primary, first, second]);

        Assert.NotNull(layout);
        Assert.Equal(first.Bounds, layout!.ViewRegion); // strict "larger": the tie keeps the first
    }

    [Fact]
    public void Plan_NoPrimary_FallsBackToTheFirstDisplayForTheHud()
    {
        var only = new DisplayInfo("\\\\.\\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), false);
        var other = new DisplayInfo("\\\\.\\DISPLAY2", new LayoutRect(1920, 0, 1280, 720), false);

        var layout = TvLayout.Plan([only, other]);

        Assert.NotNull(layout);
        Assert.Equal(only.Bounds, layout!.HudRegion); // defensive: no primary -> the first display
        Assert.Equal(other.Bounds, layout.ViewRegion);
    }

    [Fact]
    public void Plan_NullList_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => TvLayout.Plan(null!));
    }

    // --- The spanning window's bounds ------------------------------------------------------------------

    [Fact]
    public void WindowBounds_SideBySideMonitors_SpanBothExactly()
    {
        var layout = TvLayout.Plan([Primary, TvRight])!;

        Assert.Equal(new LayoutRect(0, 0, 3840, 1080), layout.WindowBounds);
    }

    [Fact]
    public void WindowBounds_TvOnTheLeft_SpansAcrossTheNegativeOrigin()
    {
        // Monitors do not have to be edge-adjacent, and the virtual desktop can start negative.
        var layout = TvLayout.Plan([Primary, TvLeft])!;

        Assert.Equal(new LayoutRect(-1920, 0, 3840, 1080), layout.WindowBounds);
    }

    [Fact]
    public void WindowBounds_StaggeredMonitors_TheBoundingRectangleCoversBoth()
    {
        // The TV sits above and right: the span covers both, the gap keeps the sky (cosmetic).
        var staggered = new DisplayInfo("\\\\.\\DISPLAY2", new LayoutRect(2000, -1080, 1920, 1080), false);
        var layout = TvLayout.Plan([Primary, staggered])!;

        Assert.Equal(new LayoutRect(0, -1080, 3920, 2160), layout.WindowBounds);
    }

    // --- The rectangle arithmetic itself ----------------------------------------------------------------

    [Fact]
    public void Union_IsTheSmallestRectangleCoveringBoth()
    {
        var a = new LayoutRect(10, 20, 100, 50);  // right 110, bottom 70
        var b = new LayoutRect(-30, 5, 40, 200);  // right 10,  bottom 205

        var union = a.Union(b);

        Assert.Equal(new LayoutRect(-30, 5, 140, 200), union); // x -30..110, y 5..205
    }

    [Fact]
    public void Union_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LayoutRect(0, 0, 1, 1).Union(null!));
    }
}

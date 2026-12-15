using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The TV-mode state machine (W5): activation needs a plannable topology, a topology poll
/// re-plans in place or auto-deactivates with a notice when the TV goes away, and notices are
/// one-shot (consumed once, then gone). The platform applies the resulting layout to its window;
/// these are the decisions it rides.
/// </summary>
public class TvModeTests
{
    private static readonly DisplayInfo Primary = new("\\\\.\\DISPLAY1", new LayoutRect(0, 0, 1920, 1080), true);
    private static readonly DisplayInfo Tv = new("\\\\.\\DISPLAY2", new LayoutRect(1920, 0, 1920, 1080), false);

    [Fact]
    public void InitialState_IsInactiveWithNoLayout()
    {
        var mode = new TvMode();

        Assert.False(mode.IsActive);
        Assert.Null(mode.Layout);
        Assert.Null(mode.Notice);
    }

    [Fact]
    public void TryActivate_TwoDisplays_ActivatesWithThePlannedLayout()
    {
        var mode = new TvMode();

        var activated = mode.TryActivate([Primary, Tv]);

        Assert.True(activated);
        Assert.True(mode.IsActive);
        Assert.Equal(TvLayout.Plan([Primary, Tv]), mode.Layout);
        Assert.Null(mode.Notice);
    }

    [Fact]
    public void TryActivate_SingleDisplay_FailsWithANotice_AndStaysOff()
    {
        var mode = new TvMode();

        var activated = mode.TryActivate([Primary]); // the single-monitor fallback: no split

        Assert.False(activated);
        Assert.False(mode.IsActive);
        Assert.Null(mode.Layout);
        Assert.NotNull(mode.Notice); // the platform surfaces why
    }

    [Fact]
    public void Deactivate_ClearsTheState()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary, Tv]);

        mode.Deactivate();

        Assert.False(mode.IsActive);
        Assert.Null(mode.Layout);
    }

    [Fact]
    public void Refresh_WhileInactive_IsANoOp()
    {
        var mode = new TvMode();

        var changed = mode.Refresh([Primary, Tv]);

        Assert.False(changed);
        Assert.False(mode.IsActive); // polling never activates: the toggle is the user's
        Assert.Null(mode.Layout);
    }

    [Fact]
    public void Refresh_UntouchedTopology_ChangesNothing()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary, Tv]);
        var layout = mode.Layout;

        var changed = mode.Refresh([Primary, Tv]);

        Assert.False(changed); // nothing to re-apply
        Assert.Same(layout, mode.Layout);
    }

    [Fact]
    public void Refresh_LayoutMoved_RePlansInPlace_AndStaysActive()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary, Tv]);

        // The desktop was rearranged: the TV moved to the left of the primary.
        var moved = new DisplayInfo("\\\\.\\DISPLAY2", new LayoutRect(-1920, 0, 1920, 1080), false);
        var changed = mode.Refresh([Primary, moved]);

        Assert.True(changed); // the platform re-spans the window
        Assert.True(mode.IsActive);
        Assert.Equal(moved.Bounds, mode.Layout!.ViewRegion);
    }

    [Fact]
    public void Refresh_TvUnplugged_AutoDeactivatesWithANotice()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary, Tv]);

        var changed = mode.Refresh([Primary]); // the TV is gone mid-flight

        Assert.True(changed);
        Assert.False(mode.IsActive); // the window restores itself to the single-screen layout
        Assert.Null(mode.Layout);
        Assert.NotNull(mode.Notice);
    }

    [Fact]
    public void Refresh_TvComesBack_DoesNotReActivateOnItsOwn()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary, Tv]);
        mode.Refresh([Primary]); // unplugged -> auto-off

        var changed = mode.Refresh([Primary, Tv]); // plugged back in

        Assert.False(changed);
        Assert.False(mode.IsActive); // re-activation is the user's toggle, not the poll's
    }

    [Fact]
    public void ConsumeNotice_TakesItOnce_AndClears()
    {
        var mode = new TvMode();
        mode.TryActivate([Primary]); // fails with a notice

        var first = mode.ConsumeNotice();
        var second = mode.ConsumeNotice();

        Assert.NotNull(first);
        Assert.Null(second); // one-shot: the platform surfaces it once
        Assert.Null(mode.Notice);
    }
}

using AirCombat.Core.AI;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The input mapper: the source-agnostic <see cref="ManualInput"/> producer at the heart of W2.
/// These pin the contract both front-ends build on — axis shaping scaled to the sim's own
/// full-authority constants, the absolute-vs-rate throttle, the hold gun / afterburner, the
/// press-edge discrete commands and app edges, inversion, smoothing, reset, and live profile
/// swaps. A gamepad and a tilt rig produce the identical <see cref="ManualInput"/> through here.
/// </summary>
public class InputMapperTests
{
    // --- Flight axes ----------------------------------------------------------------------------

    [Fact]
    public void FullStickDeflection_CommandsTheSimsOwnFullAuthority()
    {
        var mapper = new InputMapper(); // XInput default
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 1.0;
        sample[ControlSlot.LeftStickY] = 1.0;
        sample[ControlSlot.RightStickX] = 1.0;

        mapper.Update(sample, 0.016);

        Assert.Equal(InputMapper.TurnFullScale, mapper.Manual.Turn, 9);
        Assert.Equal(InputMapper.ClimbFullScale, mapper.Manual.Climb, 9);
        Assert.Equal(InputMapper.RollFullScale, mapper.Manual.Roll, 9);
    }

    [Fact]
    public void FullAuthority_MatchesTheBfmControllerConstants()
    {
        // The single source of truth: the mapper's ceilings ARE the sim's command limits.
        Assert.Equal(BfmController.MaxTurn, InputMapper.TurnFullScale, 9);
        Assert.Equal(BfmController.MaxClimb, InputMapper.ClimbFullScale, 9);
        Assert.Equal(BfmController.MaxRoll, InputMapper.RollFullScale, 9);
    }

    [Fact]
    public void NegativeDeflection_CommandsTheOppositeDirection()
    {
        var mapper = new InputMapper();
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = -1.0;
        sample[ControlSlot.LeftStickY] = -1.0;
        mapper.Update(sample, 0.016);
        Assert.Equal(-InputMapper.TurnFullScale, mapper.Manual.Turn, 9);
        Assert.Equal(-InputMapper.ClimbFullScale, mapper.Manual.Climb, 9);
    }

    [Fact]
    public void StickInsideTheDeadZone_CommandsNothing()
    {
        var mapper = new InputMapper(); // stick dead zone = 0.08
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 0.05;
        sample[ControlSlot.LeftStickY] = -0.07;
        mapper.Update(sample, 0.016);
        Assert.Equal(0.0, mapper.Manual.Turn, 9);
        Assert.Equal(0.0, mapper.Manual.Climb, 9);
    }

    [Fact]
    public void InvertedBinding_FlipsTheAxis()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.Turn, Slot = ControlSlot.LeftStickX, Invert = true });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 1.0;
        mapper.Update(sample, 0.016);
        Assert.Equal(-InputMapper.TurnFullScale, mapper.Manual.Turn, 9);
    }

    [Fact]
    public void UnboundAxis_ContributesZero()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.Turn, Slot = ControlSlot.LeftStickX });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 0.5; // Turn (bound) is driven
        sample[ControlSlot.LeftStickY] = 1.0; // Climb is unbound
        sample[ControlSlot.RightStickX] = 1.0; // Roll is unbound
        mapper.Update(sample, 0.016);
        Assert.NotEqual(0.0, mapper.Manual.Turn, 9);
        Assert.Equal(0.0, mapper.Manual.Climb, 9);
        Assert.Equal(0.0, mapper.Manual.Roll, 9);
    }

    [Fact]
    public void Manual_IsAStableInstance_AcrossFrames()
    {
        var mapper = new InputMapper();
        var first = mapper.Manual;
        mapper.Update(new InputSample(), 0.016);
        Assert.Same(first, mapper.Manual); // the front-end attaches this once; it must not be swapped
    }

    // --- Throttle ---------------------------------------------------------------------------------

    [Fact]
    public void ThrottleAxis_IsAbsolute_FromTheTrigger()
    {
        var mapper = new InputMapper(); // XInput default: RightTrigger = absolute throttle (dz 0.05)
        var sample = new InputSample();

        sample[ControlSlot.RightTrigger] = 1.0;
        mapper.Update(sample, 0.016);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9);

        sample[ControlSlot.RightTrigger] = 0.0;
        mapper.Update(sample, 0.016);
        Assert.Equal(0.0, mapper.Manual.Throttle, 9);

        sample[ControlSlot.RightTrigger] = 0.525; // (0.525 - 0.05) / 0.95 = 0.5
        mapper.Update(sample, 0.016);
        Assert.Equal(0.5, mapper.Manual.Throttle, 9);
    }

    [Fact]
    public void ThrottleRate_IntegratesWhileHeld()
    {
        var profile = new BindingProfile { Name = "rate" };
        profile.Set(new InputBinding { Action = ManualAction.ThrottleUp, Slot = ControlSlot.ButtonA, Rate = 0.5 });
        profile.Set(new InputBinding { Action = ManualAction.ThrottleDown, Slot = ControlSlot.ButtonB, Rate = 0.5 });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();

        // Starts at full power (the ManualInput default); trim down for a second.
        sample[ControlSlot.ButtonB] = 1.0;
        mapper.Update(sample, 1.0);
        Assert.Equal(0.5, mapper.Manual.Throttle, 9);

        // Trim back up.
        sample[ControlSlot.ButtonB] = 0.0;
        sample[ControlSlot.ButtonA] = 1.0;
        mapper.Update(sample, 1.0);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9);

        // Both at once cancel out.
        sample[ControlSlot.ButtonB] = 1.0;
        mapper.Update(sample, 1.0);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9);
    }

    [Fact]
    public void ThrottleRate_ClampsAtTheEnds()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.ThrottleDown, Slot = ControlSlot.ButtonA, Rate = 5.0 });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();
        sample[ControlSlot.ButtonA] = 1.0;
        mapper.Update(sample, 10.0); // 5/s * 10s would overshoot; clamped to 0
        Assert.Equal(0.0, mapper.Manual.Throttle, 9);
    }

    [Fact]
    public void ThrottleAxis_WinsOverTheRatePair()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.ThrottleAxis, Slot = ControlSlot.RightTrigger, Unipolar = true });
        profile.Set(new InputBinding { Action = ManualAction.ThrottleUp, Slot = ControlSlot.ButtonA, Rate = 1.0 });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();
        sample[ControlSlot.RightTrigger] = 0.5;
        sample[ControlSlot.ButtonA] = 1.0; // would integrate up, but the axis is absolute
        mapper.Update(sample, 1.0);
        Assert.Equal(0.5, mapper.Manual.Throttle, 3);
    }

    [Fact]
    public void NoThrottleBound_LeavesTheIntegratorUntouched()
    {
        var profile = new BindingProfile(); // nothing bound
        var mapper = new InputMapper(profile);
        mapper.Update(new InputSample(), 1.0);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9); // stays at the default full power
    }

    // --- Holds ------------------------------------------------------------------------------------

    [Fact]
    public void Afterburner_IsHeld_WhileItsSlotIsHeld()
    {
        var mapper = new InputMapper(); // BumperRight = afterburner
        var sample = new InputSample();
        sample[ControlSlot.BumperRight] = 1.0;
        mapper.Update(sample, 0.016);
        Assert.True(mapper.Manual.Afterburner);
        sample[ControlSlot.BumperRight] = 0.0;
        mapper.Update(sample, 0.016);
        Assert.False(mapper.Manual.Afterburner);
    }

    [Fact]
    public void Gun_IsAHold_NotAnEdge()
    {
        var mapper = new InputMapper(); // LeftTrigger = gun
        var sample = new InputSample();
        sample[ControlSlot.LeftTrigger] = 1.0;
        mapper.Update(sample, 0.016);
        Assert.True(mapper.GunHeld);
        mapper.Update(sample, 0.016); // still held: stays held (the front-end queues per tick)
        Assert.True(mapper.GunHeld);
        Assert.Empty(mapper.CommandEdges); // the gun is not a discrete edge
        sample[ControlSlot.LeftTrigger] = 0.0;
        mapper.Update(sample, 0.016);
        Assert.False(mapper.GunHeld);
    }

    [Fact]
    public void AnalogHold_ThresholdsAtHalf()
    {
        var mapper = new InputMapper(); // LeftTrigger = gun (analog)
        var sample = new InputSample();
        sample[ControlSlot.LeftTrigger] = 0.4;
        mapper.Update(sample, 0.016);
        Assert.False(mapper.GunHeld);
        sample[ControlSlot.LeftTrigger] = 0.6;
        mapper.Update(sample, 0.016);
        Assert.True(mapper.GunHeld);
    }

    // --- Press edges ------------------------------------------------------------------------------

    [Fact]
    public void DiscreteCommands_FireOnceOnThePressEdge()
    {
        var mapper = new InputMapper(); // ButtonA = LaunchIr
        var sample = new InputSample();
        sample[ControlSlot.ButtonA] = 1.0;

        mapper.Update(sample, 0.016);
        Assert.Contains(ManualCommandKind.LaunchIr, mapper.CommandEdges);

        mapper.Update(sample, 0.016); // still held: no second edge
        Assert.Empty(mapper.CommandEdges);

        sample[ControlSlot.ButtonA] = 0.0;
        mapper.Update(sample, 0.016);
        Assert.Empty(mapper.CommandEdges);

        sample[ControlSlot.ButtonA] = 1.0;
        mapper.Update(sample, 0.016); // pressed again: a new edge
        Assert.Contains(ManualCommandKind.LaunchIr, mapper.CommandEdges);
    }

    [Fact]
    public void SimCommands_EmitInAStableOrder()
    {
        var mapper = new InputMapper();
        var sample = new InputSample();
        sample.Press(ControlSlot.ButtonA);      // LaunchIr
        sample.Press(ControlSlot.ButtonX);      // LaunchSarh
        sample.Press(ControlSlot.ButtonY);      // LaunchArh
        sample.Press(ControlSlot.ButtonB);      // CycleTarget
        sample.Press(ControlSlot.BumperLeft);   // DeployCountermeasures

        mapper.Update(sample, 0.016);
        Assert.Equal(
            new[]
            {
                ManualCommandKind.LaunchIr,
                ManualCommandKind.LaunchSarh,
                ManualCommandKind.LaunchArh,
                ManualCommandKind.CycleTarget,
                ManualCommandKind.DeployCountermeasures,
            },
            mapper.CommandEdges);
    }

    [Fact]
    public void AppEdges_FireOnce_PerFrame()
    {
        var mapper = new InputMapper(); // Start = pause, DPadUp = take, DPadDown = release
        var sample = new InputSample();
        sample.Press(ControlSlot.Start);
        sample.Press(ControlSlot.DPadUp);
        sample.Press(ControlSlot.DPadDown);

        mapper.Update(sample, 0.016);
        Assert.True(mapper.PauseEdge);
        Assert.True(mapper.TakeEdge);
        Assert.True(mapper.ReleaseEdge);

        mapper.Update(sample, 0.016); // held: edges clear
        Assert.False(mapper.PauseEdge);
        Assert.False(mapper.TakeEdge);
        Assert.False(mapper.ReleaseEdge);
    }

    // --- Smoothing + reset + profile swaps --------------------------------------------------------

    [Fact]
    public void Smoothing_GlidesTheAxis_TowardsFullDeflection()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.Turn, Slot = ControlSlot.LeftStickX, SmoothTau = 0.1, DeadZone = 0.0 });
        var mapper = new InputMapper(profile);
        var dt = 0.016;

        var rest = new InputSample();
        mapper.Update(rest, dt); // seed the filter at 0
        Assert.Equal(0.0, mapper.Manual.Turn, 9);

        var full = new InputSample();
        full[ControlSlot.LeftStickX] = 1.0;
        mapper.Update(full, dt);
        var alpha = 1.0 - Math.Exp(-dt / 0.1);
        Assert.Equal(alpha * InputMapper.TurnFullScale, mapper.Manual.Turn, 6);
        Assert.InRange(mapper.Manual.Turn, 0.0, InputMapper.TurnFullScale);

        for (var i = 0; i < 400; i++)
        {
            mapper.Update(full, dt);
        }

        Assert.Equal(InputMapper.TurnFullScale, mapper.Manual.Turn, 2);
    }

    [Fact]
    public void Reset_CentersTheAxesAndRestoresFullThrottle()
    {
        var mapper = new InputMapper();
        var sample = new InputSample();
        sample[ControlSlot.LeftStickX] = 1.0;
        sample[ControlSlot.RightTrigger] = 0.0; // throttle to zero
        mapper.Update(sample, 0.016);
        Assert.NotEqual(0.0, mapper.Manual.Turn, 9);
        Assert.Equal(0.0, mapper.Manual.Throttle, 9);

        mapper.Reset();
        Assert.Equal(0.0, mapper.Manual.Turn, 9);
        Assert.Equal(0.0, mapper.Manual.Climb, 9);
        Assert.Equal(0.0, mapper.Manual.Roll, 9);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9);
        Assert.False(mapper.Manual.Afterburner);
        Assert.False(mapper.GunHeld);
        Assert.Empty(mapper.CommandEdges);
        Assert.False(mapper.PauseEdge);
    }

    [Fact]
    public void SetProfile_SwapsTheBindingsLive()
    {
        var mapper = new InputMapper();
        var sample = new InputSample();
        sample[ControlSlot.RightStickX] = 1.0;
        mapper.Update(sample, 0.016);
        Assert.NotEqual(0.0, mapper.Manual.Roll, 9); // default binds Roll

        var noRoll = new BindingProfile(); // binds nothing
        mapper.SetProfile(noRoll);
        mapper.Update(sample, 0.016);
        Assert.Equal(0.0, mapper.Manual.Roll, 9); // the re-shaped profile no longer drives Roll
    }

    [Fact]
    public void BadDeltaTime_IsTreatedAsNoAdvance()
    {
        var profile = new BindingProfile();
        profile.Set(new InputBinding { Action = ManualAction.ThrottleDown, Slot = ControlSlot.ButtonA, Rate = 1.0 });
        var mapper = new InputMapper(profile);
        var sample = new InputSample();
        sample[ControlSlot.ButtonA] = 1.0;

        mapper.Update(sample, double.NaN);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9); // NaN dt -> no integration
        mapper.Update(sample, -5.0);
        Assert.Equal(1.0, mapper.Manual.Throttle, 9); // negative dt -> no integration
    }

    [Fact]
    public void NullSample_Throws()
    {
        var mapper = new InputMapper();
        Assert.Throws<ArgumentNullException>(() => mapper.Update(null!, 0.016));
    }
}
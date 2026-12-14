using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The binding model: the XInput preset's shape, the edit operations the remap UI drives
/// (set / remove / clone), and the hand-editable JSON round-trip with strict failure on a broken
/// file. The shared library owns this model (the canonical Tier A entry), so both front-ends
/// remap identically.
/// </summary>
public class BindingProfileTests
{
    // --- The XInput preset -----------------------------------------------------------------------

    [Fact]
    public void XInputDefault_BindsTheExpectedLayout()
    {
        var profile = BindingProfile.XInputDefault;
        Assert.Equal(ControlSlot.LeftStickX, profile.Find(ManualAction.Turn)!.Slot);
        Assert.Equal(ControlSlot.LeftStickY, profile.Find(ManualAction.Climb)!.Slot);
        Assert.Equal(ControlSlot.RightStickX, profile.Find(ManualAction.Roll)!.Slot);
        Assert.Equal(ControlSlot.RightTrigger, profile.Find(ManualAction.ThrottleAxis)!.Slot);
        Assert.True(profile.Find(ManualAction.ThrottleAxis)!.Unipolar);
        Assert.Equal(ControlSlot.LeftTrigger, profile.Find(ManualAction.FireGun)!.Slot);
        Assert.Equal(ControlSlot.BumperRight, profile.Find(ManualAction.Afterburner)!.Slot);
        Assert.Equal(ControlSlot.ButtonA, profile.Find(ManualAction.LaunchIr)!.Slot);
        Assert.Equal(ControlSlot.Start, profile.Find(ManualAction.Pause)!.Slot);
        Assert.Equal(ControlSlot.DPadUp, profile.Find(ManualAction.TakeControls)!.Slot);
        Assert.Equal(ControlSlot.DPadDown, profile.Find(ManualAction.ReleaseControls)!.Slot);
    }

    [Fact]
    public void XInputDefault_ReturnsAFreshInstanceEachCall()
    {
        var a = BindingProfile.XInputDefault;
        var b = BindingProfile.XInputDefault;
        Assert.NotSame(a, b);
        a.SetBinding(ManualAction.Turn, ControlSlot.ButtonA); // mutate one
        Assert.Equal(ControlSlot.LeftStickX, b.Find(ManualAction.Turn)!.Slot); // the other is untouched
    }

    // --- Edit operations --------------------------------------------------------------------------

    [Fact]
    public void SetBinding_CreatesThenUpdates_KeepingShaping()
    {
        var profile = new BindingProfile();
        var created = profile.SetBinding(ManualAction.Turn, ControlSlot.LeftStickX);
        created.DeadZone = 0.1;
        profile.SetBinding(ManualAction.Turn, ControlSlot.DPadLeft); // rebind keeps the shaping
        var turn = profile.Find(ManualAction.Turn)!;
        Assert.Equal(ControlSlot.DPadLeft, turn.Slot);
        Assert.Equal(0.1, turn.DeadZone, 9);
    }

    [Fact]
    public void Remove_DropsTheBinding()
    {
        var profile = BindingProfile.XInputDefault;
        Assert.True(profile.Remove(ManualAction.Roll));
        Assert.Null(profile.Find(ManualAction.Roll));
        Assert.False(profile.Remove(ManualAction.Roll)); // already gone -> false
        Assert.NotNull(profile.Find(ManualAction.Turn)); // other actions are untouched
    }

    [Fact]
    public void Clone_IsADeepCopy()
    {
        var original = BindingProfile.XInputDefault;
        var clone = original.Clone();
        clone.Find(ManualAction.Turn)!.Slot = ControlSlot.ButtonA;
        clone.Name = "Edited";
        Assert.Equal(ControlSlot.LeftStickX, original.Find(ManualAction.Turn)!.Slot);
        Assert.NotEqual("Edited", original.Name);
        Assert.NotSame(original.Find(ManualAction.Turn), clone.Find(ManualAction.Turn));
    }

    [Fact]
    public void BoundActions_AreInDeclarationOrder()
    {
        var profile = BindingProfile.XInputDefault;
        var actions = profile.BoundActions.ToList();
        Assert.Equal(actions.OrderBy(a => (int)a), actions); // sorted by enum value
        Assert.Contains(ManualAction.Turn, actions);
    }

    // --- JSON round-trip --------------------------------------------------------------------------

    [Fact]
    public void Json_RoundTripsAPreset()
    {
        var original = BindingProfile.XInputDefault;
        var json = original.ToJson();
        var loaded = BindingProfile.FromJson(json);

        Assert.Equal(original.Name, loaded.Name);
        Assert.Equal(original.Bindings.Count, loaded.Bindings.Count);
        foreach (var action in original.BoundActions)
        {
            var o = original.Find(action)!;
            var l = loaded.Find(action)!;
            Assert.Equal(o.Slot, l.Slot);
            Assert.Equal(o.Invert, l.Invert);
            Assert.Equal(o.Gain, l.Gain, 9);
            Assert.Equal(o.DeadZone, l.DeadZone, 9);
            Assert.Equal(o.SmoothTau, l.SmoothTau, 9);
            Assert.Equal(o.Unipolar, l.Unipolar);
            Assert.Equal(o.Rate, l.Rate, 9);
        }
    }

    [Fact]
    public void Json_PreservesCustomShaping()
    {
        var profile = new BindingProfile { Name = "My rig" };
        profile.Set(new InputBinding
        {
            Action = ManualAction.Climb,
            Slot = ControlSlot.LeftStickY,
            Invert = true,
            Center = 0.05,
            Gain = 1.4,
            DeadZone = 0.12,
            SmoothTau = 0.08,
            Unipolar = false,
            Rate = 0.7,
        });

        var loaded = BindingProfile.FromJson(profile.ToJson());
        var climb = loaded.Find(ManualAction.Climb)!;
        Assert.Equal("My rig", loaded.Name);
        Assert.True(climb.Invert);
        Assert.Equal(0.05, climb.Center, 9);
        Assert.Equal(1.4, climb.Gain, 9);
        Assert.Equal(0.12, climb.DeadZone, 9);
        Assert.Equal(0.08, climb.SmoothTau, 9);
        Assert.Equal(0.7, climb.Rate, 9);
    }

    [Fact]
    public void Json_IsHumanReadable_EnumsAsNames()
    {
        var json = BindingProfile.XInputDefault.ToJson();
        Assert.Contains("\"Turn\"", json);
        Assert.Contains("\"LeftStickX\"", json);
        Assert.Contains("\"XInput (default)\"", json);
    }

    [Fact]
    public void FromJson_ThrowsOnMalformedJson()
    {
        Assert.Throws<InvalidDataException>(() => BindingProfile.FromJson("{ not json"));
        Assert.Throws<InvalidDataException>(() => BindingProfile.FromJson(""));
    }

    [Fact]
    public void FromJson_ThrowsOnUnknownActionOrSlot()
    {
        var badAction = """{"Name":"x","Bindings":[{"Action":"WarpSpeed","Slot":"ButtonA"}]}""";
        Assert.Throws<InvalidDataException>(() => BindingProfile.FromJson(badAction));

        var badSlot = """{"Name":"x","Bindings":[{"Action":"Turn","Slot":"HyperStick"}]}""";
        Assert.Throws<InvalidDataException>(() => BindingProfile.FromJson(badSlot));
    }

    [Fact]
    public void FromJson_EmptyBindings_IsAnEmptyProfile()
    {
        var loaded = BindingProfile.FromJson("""{"Name":"blank","Bindings":[]}""");
        Assert.Equal("blank", loaded.Name);
        Assert.Empty(loaded.Bindings);
    }
}
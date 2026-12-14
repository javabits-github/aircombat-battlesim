using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The canonical event->cue mapping (W3): the single source of truth that turns battle state into
/// haptic/audio cues. These pin the mapping so the Windows and iOS bridges drive off identical
/// cues  -  gun rumble, launch/hit/kill transients, MAW directional buzz, and the engine/wind
/// reactive inputs  -  and so W2's provisional vibration behaviour survives the lift verbatim.
/// </summary>
public class CockpitCueMapperTests
{
    [Fact]
    public void GunHeld_RumblesBothMotors()
    {
        var mapper = new CockpitCueMapper();
        var cues = mapper.Update(0.016, gunHeld: true, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());

        Assert.Equal(CockpitCueMapper.GunRumble, cues.LeftMotor, 6);
        Assert.Equal(CockpitCueMapper.GunRumble, cues.RightMotor, 6);
        Assert.True(cues.GunFiring);
    }

    [Fact]
    public void NoCues_IsSilent()
    {
        var mapper = new CockpitCueMapper();
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());

        Assert.Equal(0.0, cues.LeftMotor, 6);
        Assert.Equal(0.0, cues.RightMotor, 6);
        Assert.False(cues.Launch);
        Assert.False(cues.KillConfirm);
        Assert.False(cues.HitConfirm);
        Assert.False(cues.RwrAlert);
        Assert.False(cues.InboundMissile);
    }

    [Fact]
    public void LaunchEdge_FiresTransient_ThenDecays()
    {
        var mapper = new CockpitCueMapper();
        var cues = mapper.Update(0.016, false, [ManualCommandKind.LaunchSarh], frame: null, Array.Empty<SimEvent>());

        Assert.True(cues.Launch);
        Assert.Equal(CockpitCueMapper.LaunchIntensity, cues.LeftMotor, 6);
        Assert.Equal(CockpitCueMapper.LaunchIntensity, cues.RightMotor, 6);

        // Still active within the window.
        var mid = mapper.Update(0.1, false, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());
        Assert.True(mid.Launch);

        // Gone once the duration elapses.
        var done = mapper.Update(1.0, false, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());
        Assert.False(done.Launch);
        Assert.Equal(0.0, done.LeftMotor, 6);
    }

    [Fact]
    public void KillEvent_FiresKillConfirm()
    {
        var mapper = new CockpitCueMapper();
        var events = new List<SimEvent> { new(1.0, SimEventType.Kill, "k") };
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);

        Assert.True(cues.KillConfirm);
        Assert.False(cues.HitConfirm);
        Assert.Equal(CockpitCueMapper.KillConfirmIntensity, cues.LeftMotor, 6);
    }

    [Fact]
    public void HitEvent_FiresHitConfirm_ButKillDominates()
    {
        var mapper = new CockpitCueMapper();
        var events = new List<SimEvent> { new(1.0, SimEventType.Hit, "h") };
        var hit = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        Assert.True(hit.HitConfirm);
        Assert.False(hit.KillConfirm);
        Assert.Equal(CockpitCueMapper.HitConfirmIntensity, hit.LeftMotor, 6);

        // A kill appended after the hit dominates.
        events.Add(new SimEvent(2.0, SimEventType.Kill, "k"));
        var kill = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        Assert.True(kill.KillConfirm);
        Assert.False(kill.HitConfirm);
        Assert.Equal(CockpitCueMapper.KillConfirmIntensity, kill.LeftMotor, 6);
    }

    [Fact]
    public void EventCursor_FoldsOnlyNewEvents()
    {
        var mapper = new CockpitCueMapper();
        var events = new List<SimEvent> { new(1.0, SimEventType.Hit, "h") };
        mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        // Drain the transient.
        mapper.Update(1.0, false, Array.Empty<ManualCommandKind>(), frame: null, events);

        // No new events -> no new transient.
        var again = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        Assert.False(again.HitConfirm);
        Assert.Equal(0.0, again.LeftMotor, 6);
    }

    [Fact]
    public void RadioEvent_FiresRadioBlip()
    {
        var mapper = new CockpitCueMapper();
        var events = new List<SimEvent> { new(1.0, SimEventType.Radio, "bandit") };
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        Assert.True(cues.RadioBlip);
        var done = mapper.Update(1.0, false, Array.Empty<ManualCommandKind>(), frame: null, events);
        Assert.False(done.RadioBlip);
    }

    [Fact]
    public void MawBearing_DrivesTheCorrectMotor()
    {
        var mapper = new CockpitCueMapper();

        var left = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), FrameWithMaw(-45), Array.Empty<SimEvent>());
        Assert.Equal(CockpitCueMapper.MawIntensity, left.LeftMotor, 6);
        Assert.Equal(0.0, left.RightMotor, 6);
        Assert.True(left.InboundMissile);

        var right = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), FrameWithMaw(45), Array.Empty<SimEvent>());
        Assert.Equal(0.0, right.LeftMotor, 6);
        Assert.Equal(CockpitCueMapper.MawIntensity, right.RightMotor, 6);

        var center = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), FrameWithMaw(0), Array.Empty<SimEvent>());
        Assert.Equal(CockpitCueMapper.MawIntensity * 0.5, center.LeftMotor, 6);
        Assert.Equal(CockpitCueMapper.MawIntensity * 0.5, center.RightMotor, 6);
    }

    [Fact]
    public void MawInboundWithoutBearing_BuzzesBothSides()
    {
        var mapper = new CockpitCueMapper();
        var frame = FrameWithWarnings(new HudWarnings(Rwr: false, GroundRwr: false, InboundMissile: true, InboundBearingDeg: null));
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame, Array.Empty<SimEvent>());
        Assert.Equal(CockpitCueMapper.MawIntensity * 0.5, cues.LeftMotor, 6);
        Assert.Equal(CockpitCueMapper.MawIntensity * 0.5, cues.RightMotor, 6);
        Assert.True(cues.InboundMissile);
        Assert.Null(cues.InboundBearingDeg);
    }

    [Fact]
    public void FrameState_FlowsIntoReactiveCues()
    {
        var mapper = new CockpitCueMapper();
        var frame = Frame(throttle: 0.8, speedMs: 350.0, afterburner: true, rwr: true);
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame, Array.Empty<SimEvent>());

        Assert.Equal(0.8, cues.EngineThrottle, 6);
        Assert.Equal(350.0 / CockpitCueMapper.ReferenceTopSpeedMs, cues.AirspeedFraction, 6);
        Assert.True(cues.Afterburner);
        Assert.True(cues.RwrAlert);
    }

    [Fact]
    public void Reset_ClearsTransientsAndCursor()
    {
        var mapper = new CockpitCueMapper();
        var events = new List<SimEvent> { new(1.0, SimEventType.Kill, "k") };
        mapper.Update(0.016, false, [ManualCommandKind.LaunchIr], frame: null, events);

        mapper.Reset();

        // Same events list but cursor was reset: the kill would re-fire, which is correct for a
        // fresh battle; the important bit is the launch transient is gone.
        var cues = mapper.Update(0.016, false, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());
        Assert.False(cues.Launch);
        Assert.Equal(0.0, cues.LeftMotor, 6);
    }

    [Fact]
    public void NegativeOrNaNDelta_TreatedAsZero()
    {
        var mapper = new CockpitCueMapper();
        mapper.Update(0.1, false, [ManualCommandKind.LaunchIr], frame: null, Array.Empty<SimEvent>());
        var cues = mapper.Update(double.NaN, false, Array.Empty<ManualCommandKind>(), frame: null, Array.Empty<SimEvent>());
        Assert.True(cues.Launch); // no time advanced, so the transient is still alive
    }

    private static HudFrame FrameWithMaw(double bearingDeg) =>
        FrameWithWarnings(new HudWarnings(Rwr: false, GroundRwr: false, InboundMissile: true, InboundBearingDeg: bearingDeg));

    private static HudFrame FrameWithWarnings(HudWarnings warnings) =>
        Frame(throttle: 0.5, speedMs: 200.0, afterburner: false, rwr: warnings.Rwr, warnings: warnings);

    private static HudFrame Frame(double throttle, double speedMs, bool afterburner, bool rwr, HudWarnings? warnings = null) =>
        new(
            HeadingDeg: 0,
            PitchDeg: 0,
            RollDeg: 0,
            SpeedMs: speedMs,
            AltitudeM: 1000,
            VerticalSpeedMs: 0,
            Throttle: throttle,
            Afterburner: afterburner,
            FuelFraction: 1.0,
            Integrity: 1.0,
            Callsign: "T",
            Airframe: "Test",
            IsManual: true,
            SelectedTargetId: null,
            ScopeRangeM: 10000,
            Contacts: Array.Empty<HudContactFrame>(),
            GunAmmo: 100,
            Flares: 10,
            Chaff: 10,
            Stores: Array.Empty<HudStoreFrame>(),
            Warnings: warnings ?? new HudWarnings(rwr, false, false, null),
            Ticker: Array.Empty<HudEventLine>(),
            BattleTime: 0,
            BattleResult: null,
            Seed: 1);
}

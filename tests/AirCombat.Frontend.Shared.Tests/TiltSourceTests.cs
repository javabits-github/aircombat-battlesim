using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The tilt source (iOS M2, <c>frontend-shared-core.md</c> section the two-consumer rule:
/// "gamepad first, CoreMotion tilt second"): the attitude -> raw-slot conversion (the neutral
/// pose / calibration, the full-scale angle, the [-180, 180) wrap, the ±1 clamp, the fill's
/// slot discipline, the glitch guard), and the end-to-end contract that a tilt-filled sample
/// flies the same M1 seam as the gamepad through the shared mapper. Shaping stays out of here -
/// these tests assert the raw values the <see cref="InputMapper"/> then shapes.
/// </summary>
public class TiltSourceTests
{
    // --- The neutral pose / calibration ---------------------------------------------------------

    [Fact]
    public void Uncalibrated_LevelFlightIsTheNeutral()
    {
        var tilt = new TiltSource();
        var sample = new InputSample();

        Assert.False(tilt.IsCalibrated);
        tilt.Fill(sample, 0.0, 0.0);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickY], 9);

        // Off-neutral tilts command proportionally (30° full scale by default: 12° -> 0.4).
        tilt.Fill(sample, 12.0, -7.5);
        Assert.Equal(0.4, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(-0.25, sample[ControlSlot.LeftStickY], 9);
    }

    [Fact]
    public void Calibrate_RecentersToTheCurrentPose()
    {
        var tilt = new TiltSource();
        var sample = new InputSample();

        tilt.Calibrate(10.0, -5.0);
        Assert.True(tilt.IsCalibrated);

        tilt.Fill(sample, 10.0, -5.0); // the captured pose reads as rest
        Assert.Equal(0.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickY], 9);

        tilt.Fill(sample, 40.0, -5.0); // +30° of bank from neutral = full right
        Assert.Equal(1.0, sample[ControlSlot.LeftStickX], 9);
    }

    // --- The two axes ------------------------------------------------------------------------------

    [Fact]
    public void RightBankCommandsRightTurn_NoseUpCommandsClimb()
    {
        // The sim's conventions: roll + = right wing down (-> right turn), pitch + = nose up
        // (-> climb). The slots carry the same signs (LeftStickX +1 = turn right, LeftStickY
        // +1 = climb), so the mapper's Turn / Climb come out positive.
        var tilt = new TiltSource();
        var sample = new InputSample();

        tilt.Fill(sample, 15.0, 0.0);  // half of the 30° full scale, right bank
        Assert.Equal(0.5, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickY], 9);

        tilt.Fill(sample, -45.0, 0.0); // beyond full scale: clamped
        Assert.Equal(-1.0, sample[ControlSlot.LeftStickX], 9);

        tilt.Fill(sample, 0.0, 30.0);  // full nose-up pitch
        Assert.Equal(0.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(1.0, sample[ControlSlot.LeftStickY], 9);
    }

    // --- The wrap ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(170.0, -170.0, 20.0 / 30.0)]  // -340° wraps to +20° (the short way)
    [InlineData(-170.0, 170.0, -20.0 / 30.0)] // +340° wraps to -20°
    [InlineData(175.0, -175.0, 10.0 / 30.0)]  // -350° wraps to +10°
    public void DeltasWrap_TheShortWayAround(double neutralRoll, double deviceRoll, double expected)
    {
        var tilt = new TiltSource();
        var sample = new InputSample();
        tilt.Calibrate(neutralRoll, 0.0);

        tilt.Fill(sample, deviceRoll, 0.0);
        Assert.Equal(expected, sample[ControlSlot.LeftStickX], 9);
    }

    [Fact]
    public void TheHalfTurnTie_FoldsToMinus180()
    {
        // +180° and -180° are the same half-turn; the fold keeps the range half-open
        // (single-valued). Both read as -180° -> beyond full scale -> clamped to -1.
        var tilt = new TiltSource();
        var sample = new InputSample();

        tilt.Fill(sample, 180.0, 0.0);
        Assert.Equal(-1.0, sample[ControlSlot.LeftStickX], 9);

        tilt.Fill(sample, -180.0, 0.0);
        Assert.Equal(-1.0, sample[ControlSlot.LeftStickX], 9);
    }

    // --- The full scale ---------------------------------------------------------------------------

    [Fact]
    public void FullScaleDeg_ClampsToASaneRange()
    {
        var tilt = new TiltSource();
        Assert.Equal(TiltSource.DefaultFullScaleDeg, tilt.FullScaleDeg, 9);

        tilt.FullScaleDeg = 0.0;    // div-by-zero guard
        Assert.Equal(TiltSource.MinFullScaleDeg, tilt.FullScaleDeg, 9);

        tilt.FullScaleDeg = 500.0;  // a "tilt" past a right angle
        Assert.Equal(TiltSource.MaxFullScaleDeg, tilt.FullScaleDeg, 9);

        tilt.FullScaleDeg = double.NaN; // a bogus write keeps the current value
        Assert.Equal(TiltSource.MaxFullScaleDeg, tilt.FullScaleDeg, 9);
    }

    [Fact]
    public void FullScaleDeg_ScalesSensitivity()
    {
        var tilt = new TiltSource { FullScaleDeg = 60.0 };
        var sample = new InputSample();

        tilt.Fill(sample, 30.0, 0.0); // half of a 60° full scale
        Assert.Equal(0.5, sample[ControlSlot.LeftStickX], 9);
    }

    // --- The fill's slot discipline + the glitch guard ---------------------------------------------

    [Fact]
    public void Fill_WritesOnlyTheTwoTiltSlots()
    {
        var tilt = new TiltSource();
        var sample = new InputSample();
        sample.Press(ControlSlot.ButtonA);
        sample[ControlSlot.RightStickX] = 0.7;
        sample[ControlSlot.LeftTrigger] = 0.3;

        tilt.Fill(sample, 30.0, -30.0);

        Assert.Equal(1.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(-1.0, sample[ControlSlot.LeftStickY], 9);
        Assert.Equal(1.0, sample[ControlSlot.ButtonA], 9);     // untouched
        Assert.Equal(0.7, sample[ControlSlot.RightStickX], 9); // untouched
        Assert.Equal(0.3, sample[ControlSlot.LeftTrigger], 9); // untouched
    }

    [Fact]
    public void NonFiniteAttitude_ReadsAsNeutralOnItsAxis()
    {
        // A sensor glitch must not poison the sample (the mapper's shaping would carry a NaN
        // into every downstream command); the glitched axis reads as rest, the other still flies.
        var tilt = new TiltSource();
        var sample = new InputSample();

        tilt.Fill(sample, double.NaN, 15.0);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(0.5, sample[ControlSlot.LeftStickY], 9);

        tilt.Fill(sample, double.PositiveInfinity, double.NaN);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickX], 9);
        Assert.Equal(0.0, sample[ControlSlot.LeftStickY], 9);
    }

    // --- The end-to-end contract (two sources, one seam) -------------------------------------------

    [Fact]
    public void ThroughTheMapper_TiltFliesTheSameSeamAsTheGamepad()
    {
        // The W2 contract's payoff: the tilt rig fills the same slots, and the shared mapper
        // (XInput default: Turn <- LeftStickX, Climb <- LeftStickY, dead zone 0.08, instant
        // shaping) turns them into the same ManualInput channels the gamepad drives. (The
        // throttle axis reads this sample's empty RightTrigger - M3's glue fills it.)
        var tilt = new TiltSource();
        var mapper = new InputMapper();
        var sample = new InputSample();

        tilt.Fill(sample, 30.0, 0.0); // full right bank
        mapper.Update(sample, 0.016);
        Assert.Equal(InputMapper.TurnFullScale, mapper.Manual.Turn, 9);
        Assert.Equal(0.0, mapper.Manual.Climb, 9);

        // Below the dead zone (1° = 0.033 < 0.08): rest, no command - the shaping is the
        // mapper's, not the tilt source's.
        tilt.Fill(sample, 1.0, 0.0);
        mapper.Update(sample, 0.016);
        Assert.Equal(0.0, mapper.Manual.Turn, 9);

        // Nose down: full dive (the negative end of the climb channel).
        tilt.Fill(sample, 0.0, -30.0);
        mapper.Update(sample, 0.016);
        Assert.Equal(0.0, mapper.Manual.Turn, 9);
        Assert.Equal(-InputMapper.ClimbFullScale, mapper.Manual.Climb, 9);
    }
}
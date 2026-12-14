using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;
using static AirCombat.Core.Tests.MissileTestTypes;

namespace AirCombat.Core.Tests;

/// <summary>
/// The missile launch gate (T2.1b/T4.1b): the integrated max range and the memoized
/// no-escape range in <see cref="MissileEnvelope"/>. Pure functions of their inputs (the
/// memo is keyed on quantized geometry), so the physics is verified without a simulation;
/// the two-body defender model itself is cross-checked against the live pilot in
/// <c>DefenderPolicyCrossCheckTests</c>.
/// </summary>
public class MissileEnvelopeTests
{
    // --- Launch envelope (T2.1b) ----------------------------------------------------

    [Fact]
    public void MaxRange_Positive_And_Bounded()
    {
        var r = MissileEnvelope.MaxRange(EnergyType(), 1_000, 850, 1_000, Weather.Clear());
        Assert.True(r > 0, $"Expected a positive range (got {r})");
        Assert.True(r < 100_000, $"Expected a bounded range (got {r})");
    }

    [Fact]
    public void MaxRange_Decreases_With_Target_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rLow = MissileEnvelope.MaxRange(t, 1_000, 850, 1_000, weather);  // level
        var rHigh = MissileEnvelope.MaxRange(t, 1_000, 850, 8_000, weather); // climbing to a high target
        Assert.True(rHigh < rLow, $"Expected the range to decrease for a higher target (low={rLow}, high={rHigh})");
    }

    [Fact]
    public void MaxRange_Increases_With_Launch_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rSlow = MissileEnvelope.MaxRange(t, 1_000, 500, 1_000, weather);
        var rFast = MissileEnvelope.MaxRange(t, 1_000, 1_000, 1_000, weather);
        Assert.True(rFast > rSlow, $"Expected the range to increase with launch speed (slow={rSlow}, fast={rFast})");
    }

    /// <summary>
    /// The standard gate geometry (T4.1b): the launcher at (0, 0, 1000) flying level north
    /// at 850 m/s - the missile inherits exactly this state.
    /// </summary>
    private static (Vec3 pos, Vec3 vel) Launcher() => (new Vec3(0, 0, 1_000), new Vec3(0, 850, 0));

    /// <summary>A tail-chase target 5 km ahead on the launcher's nose, fleeing north.</summary>
    private static (Vec3 pos, Vec3 vel) TailChaseTarget(double speed) => (new Vec3(0, 5_000, 1_000), new Vec3(0, speed, 0));

    /// <summary>A crossing target 5 km to the east, flying north (perpendicular to the line of sight).</summary>
    private static (Vec3 pos, Vec3 vel) CrossingTarget(double speed) => (new Vec3(5_000, 0, 1_000), new Vec3(0, speed, 0));

    [Fact]
    public void NoEscapeRange_Less_Than_MaxRange_For_Fleeing_Target()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rmax = MissileEnvelope.MaxRange(t, 1_000, 850, 1_000, weather);
        // A tail-chase (fleeing directly away): after the evade reflex the target breaks to
        // the beam and descends, and the missile must turn to track it - the turn losses
        // shrink the no-escape range below the missile's max range.
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        var rne = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rne < rmax, $"Expected the no-escape range to be less than the max range for a fleeing target (rne={rne}, rmax={rmax})");
    }

    [Fact]
    public void NoEscapeRange_Stationary_Target_Nearly_MaxRange()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rmax = MissileEnvelope.MaxRange(t, 1_000, 850, 1_000, weather);
        // A stationary target on the launcher's nose cannot break away, and the missile is
        // already aimed at it (it launches along the nose): the no-escape range is the max
        // range up to the coarse integration's error.
        var (lp, lv) = Launcher();
        var (tp, _) = TailChaseTarget(0);
        var rne = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, Vec3.Zero, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rne > 0.9 * rmax, $"Expected a stationary target to keep (nearly) the full range (rne={rne}, rmax={rmax})");
    }

    [Fact]
    public void NoEscapeRange_Crossing_Target_Less_Than_Stationary()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        var (tpS, _) = TailChaseTarget(0);
        var (tpC, tvC) = CrossingTarget(300);
        // A crossing target breaks (to the beam) and descends after the reflex: the missile
        // must turn hard to track it, and the turn's induced drag bleeds the energy that
        // would otherwise reach farther - a maneuvering target is harder than a stationary one.
        var rneStationary = MissileEnvelope.NoEscapeRange(t, lp, lv, tpS, Vec3.Zero, MissileEnvelope.EvadeReactionTime, weather);
        var rneCrossing = MissileEnvelope.NoEscapeRange(t, lp, lv, tpC, tvC, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rneCrossing < rneStationary, $"Expected a crossing (maneuvering) target to shrink the no-escape range more than a stationary one (crossing={rneCrossing}, stationary={rneStationary})");
    }

    [Fact]
    public void NoEscapeRange_Proximity_Is_In_The_Memo_Key()
    {
        // Regression (review): the memo's type hash omitted Proximity, so two types
        // identical except for the fuze radius could share a cache entry and the first
        // caller's radius would win. A wider fuze fires at a larger miss distance, so it
        // must yield a strictly larger no-escape range.
        var wide = EnergyType(proximity: 400);
        var narrow = EnergyType(proximity: 5);
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        var w = MissileEnvelope.NoEscapeRange(wide, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, Weather.Clear());
        var n = MissileEnvelope.NoEscapeRange(narrow, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, Weather.Clear());
        Assert.True(w > n, $"a 400 m fuze must extend the no-escape range (wide={w}, narrow={n})");
    }

    [Fact]
    public void NoEscapeRange_HeadOn_Target_Turns_Cold_Not_Into_The_Missile()
    {
        // The escape-direction fix (T4.1b). A head-on target (closing) is not a stationary
        // target: after the reflex it turns cold *directly away from the missile* (the live
        // DoEvade fallback), so the missile has to reverse the geometry and the no-escape
        // range is a fraction of the stationary case. An earlier draft flew the no-out-turn
        // branch straight on its current heading - for a head-on target that flew *into* the
        // missile, blessing 76-86 km shots that the fly-out could never make.
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        var (tpS, _) = TailChaseTarget(0);          // stationary, on the nose
        var tpHead = new Vec3(0, 30_000, 1_000);     // ahead, head-on
        var tvHead = new Vec3(0, -300, 0);           // closing at 300 m/s
        var rneStationary = MissileEnvelope.NoEscapeRange(t, lp, lv, tpS, Vec3.Zero, MissileEnvelope.EvadeReactionTime, weather);
        var rneHeadOn = MissileEnvelope.NoEscapeRange(t, lp, lv, tpHead, tvHead, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rneHeadOn < 0.6 * rneStationary,
            $"Expected a head-on target (which turns cold) to have a much shorter no-escape range than a stationary one (head-on={rneHeadOn}, stationary={rneStationary})");
    }

    [Fact]
    public void NoEscapeRange_Faster_Crossing_Target_Shrinks_More()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        // A faster crossing target swings around with a higher angular rate, so the missile
        // must turn harder (more induced drag) and the no-escape range shrinks. The speeds
        // are a band-widths' (100 m/s) *several* bands apart: the estimate is memoized per
        // geometry class, so it resolves speed differences only above the class's coarseness.
        var (tpSlow, tvSlow) = CrossingTarget(100);
        var (tpFast, tvFast) = CrossingTarget(500);
        var rneSlow = MissileEnvelope.NoEscapeRange(t, lp, lv, tpSlow, tvSlow, MissileEnvelope.EvadeReactionTime, weather);
        var rneFast = MissileEnvelope.NoEscapeRange(t, lp, lv, tpFast, tvFast, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rneFast < rneSlow, $"Expected a faster crossing target to shrink the no-escape range more (slow={rneSlow}, fast={rneFast})");
    }

    [Fact]
    public void MaxRange_Legacy_Returns_Scalar() =>
        Assert.Equal(28_000, MissileEnvelope.MaxRange(LegacyType(), 1_000, 850, 1_000, Weather.Clear()), 3);

    [Fact]
    public void NoEscapeRange_Legacy_Scales_With_Fleeing()
    {
        // The legacy no-escape range is MaxRange * (1 - fleeing/Speed). The target speed and
        // reaction time are ignored for a legacy (non-energy-model) missile.
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(425); // fleeing at half the missile's design speed
        var rne = MissileEnvelope.NoEscapeRange(LegacyType(), lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, Weather.Clear());
        Assert.Equal(28_000 * 0.5, rne, 3);
    }

    // --- Evade reflex (T1.4, T2.1c) and the defender model (T4.1b) -------------------

    [Fact]
    public void NoEscapeRange_TailChase_Grows_With_Longer_Reflex()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        // In a tail chase both fly radially during the reflex, and the missile (850 m/s) is
        // faster than the target (300 m/s): a longer reflex closes more of the gap *before*
        // the target breaks to the beam, so the costly turn starts from a shorter range and
        // the no-escape range grows. (The reflex is a window of gap closure only because the
        // missile closes on the target during it; a target that flees faster than the
        // missile would shrink it instead.)
        var rneShort = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, 0.5, weather);
        var rneLong = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, 1.5, weather);
        Assert.True(rneLong > rneShort, $"Expected a longer evade reflex to grow the no-escape range in a tail chase (short={rneShort}, long={rneLong})");
    }

    [Fact]
    public void NoEscapeRange_Guidance_Flag_Is_In_The_Memo_Key()
    {
        // Regression (T4.3(d)): the defender profile branches on the seeker type - a
        // radar-guided missile is notched first (the beam held level for the Notch safety
        // cap, the live Notch law), an IR one breaks immediately (the plain Break phase).
        // The memo's type hash must include the guidance flag, or two types identical
        // except for the seeker would share a cache entry and the first caller's defender
        // profile would win. The two profiles differ, so their no-escape ranges must too.
        // Measured on the standard gate geometry (tail chase, 1 km - below the combat
        // altitude floor, so both profiles are level and the difference is the beam-phase
        // length: 3.5 s vs 6.5 s): the longer beam hold keeps the target inside the
        // missile's closing zone longer before its cold turn, so the notch profile is
        // tracked more easily in the gate's coarse model (radar ~ 6.5 km vs IR ~ 4.5 km).
        // (The gate keeps the coarse lead-point predictor - the live fly-out's PN defeat
        // at the beam is not mirrored here; the gate is a launch filter, T4.3(a) boundary.)
        var ir = EnergyType();
        var radar = RadarType();
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        var rIr = MissileEnvelope.NoEscapeRange(ir, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, Weather.Clear());
        var rRadar = MissileEnvelope.NoEscapeRange(radar, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, Weather.Clear());
        Assert.True(rRadar > rIr,
            $"a radar-guided missile's notch defender must not share the IR break's cache entry (radar={rRadar}, ir={rIr})");
    }

    [Fact]
    public void NoEscapeRange_Is_Deterministic()
    {
        // The memoized estimate is a pure function of the quantized inputs: the same call
        // (a cache hit) returns exactly what a recompute would.
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        var (tp, tv) = CrossingTarget(300);
        var r1 = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        var r2 = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        Assert.Equal(r1, r2);
    }

    /// <summary>
    /// A copy of <paramref name="t"/> with half the motor (the T4.1f mutation):
    /// <c>BoostThrust</c> and <c>SustainThrust</c> halved, every other property verbatim
    /// (<see cref="MissileType"/> is init-only, so the clone is by hand).
    /// </summary>
    private static MissileType HalveThrust(MissileType t) => new()
    {
        Name = t.Name,
        FoxNumber = t.FoxNumber,
        IsRadarGuided = t.IsRadarGuided,
        IsAntiRadiation = t.IsAntiRadiation,
        Speed = t.Speed,
        MaxRange = t.MaxRange,
        LaunchRange = t.LaunchRange,
        LockRange = t.LockRange,
        MaxAspect = t.MaxAspect,
        MaxTurnG = t.MaxTurnG,
        Pk = t.Pk,
        Proximity = t.Proximity,
        LethalRadius = t.LethalRadius,
        WarheadClass = t.WarheadClass, // F3: the mutation is physical (the motor) only -
        FuzeArmTime = t.FuzeArmTime,   // the warhead class/fuze stay verbatim with the source
        SeekerRange = t.SeekerRange,
        SeekerError = t.SeekerError,
        MinLaunchRange = t.MinLaunchRange,
        ReacquireDelay = t.ReacquireDelay,
        LaunchMass = t.LaunchMass,
        PropellantMass = t.PropellantMass,
        BoostThrust = t.BoostThrust / 2,
        BoostTime = t.BoostTime,
        SustainThrust = t.SustainThrust / 2,
        SustainTime = t.SustainTime,
        ReferenceArea = t.ReferenceArea,
        Cd0 = t.Cd0,
        ClMax = t.ClMax,
        LoftAngle = t.LoftAngle,
    };

    [Fact]
    public void NoEscapeRange_Distinguishes_Mutated_Catalog()
    {
        // The memo key hashes the integration-relevant missile fields (not just the name),
        // so a mutated catalog (halved motor - the T4.1f mutation check) never reads a stale
        // entry: a weaker motor can only shorten the no-escape range. The real AIM-9X is a
        // boost-and-coast solid motor (sustain = 0): launched below its design speed it
        // accelerates during the boost and then coasts and decays, so halving the boost
        // thrust leaves it slower at burnout and shortens the range. (A synthetic type whose
        // motor outruns its drag everywhere stays pinned at the speed cap and is insensitive
        // to the mutation, so the test uses the real data-driven missile, as the T4.1f
        // mutation check does.)
        var t = TestData.MissileCatalog().Find("AIM-9X") ?? throw new InvalidOperationException("no AIM-9X");
        var mutated = HalveThrust(t);
        var weather = Weather.Clear();
        var lp = new Vec3(0, 0, 1_000);
        var lv = new Vec3(0, 500, 0); // below the 850 design speed: the motor matters
        var (tp, tv) = TailChaseTarget(300);
        var rne = MissileEnvelope.NoEscapeRange(t, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        var rneMutated = MissileEnvelope.NoEscapeRange(mutated, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rneMutated < rne, $"Expected a halved motor to shorten the no-escape range (mutated={rneMutated}, base={rne})");
    }

    // --- F1: the seeker gimbal in the gate's fly-out -----------------------------------
    // The gate's two-body prediction asks the same cone test as the live fly-out (the
    // single policy source, the B1 lesson): the seeker tracks only while the target stays
    // within the gimbal limit of the missile's axis. The *consequence* of a lost lock is
    // deliberately asymmetric: an IR missile has no midcourse datalink, so the gate's IR
    // missile flies straight while blind (the coarse stand-in for the live coast); a
    // radar-guided one keeps the predictor steer - the coarse stand-in for the launcher's
    // midcourse picture the live model falls through to.

    [Fact]
    public void The_Seeker_Gimbal_Flips_An_Ir_Missiles_Gate_Verdict()
    {
        // The standard beam geometry (the launcher's crossing target): the target starts
        // 5 km abeam, 90° off the launch axis, flying parallel. A narrow-gimbal IR missile
        // (~20° field of regard) is blind from the first step - it flies straight along
        // the launch axis and never comes within the fuze radius of a target that stays
        // abeam. The unlimited seeker curves onto the predicted point and runs it down
        // (850 m/s against a 300->650 m/s defender). The cone is the only difference.
        var (lp, lv) = Launcher();
        var (tp, tv) = CrossingTarget(300);
        var weather = Weather.Clear();
        var narrow = LegacyType(gimbalLimit: 0.35);
        var unlimited = LegacyType();
        Assert.False(MissileIntercept.Intercept(narrow, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather),
            "a beam shot at a target 90° off-axis is outside any seeker's field of regard: the IR missile flies straight and misses");
        Assert.True(MissileIntercept.Intercept(unlimited, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather),
            "the unlimited seeker curves onto the crossing target and intercepts");
    }

    [Fact]
    public void The_Seeker_Gimbal_Does_Not_Steer_A_Radar_Guided_Missile_Off_Its_Predictor()
    {
        // The deliberate asymmetry: a radar-guided missile that loses the seeker cone
        // keeps the gate's predictor steer - the coarse stand-in for the launcher's
        // midcourse picture the live model falls through to (the gate assumes the picture
        // is held, as it is at launch). Only the IR missile (no datalink) flies straight
        // while blind. Same geometry, same type except the gimbal: the verdicts must be
        // identical (the cone test is never even read for a radar-guided type).
        var (lp, lv) = Launcher();
        var (tp, tv) = CrossingTarget(300);
        var weather = Weather.Clear();
        var narrow = RadarType(gimbalLimit: 0.35);
        var unlimited = RadarType();
        var verdictNarrow = MissileIntercept.Intercept(narrow, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        var verdictUnlimited = MissileIntercept.Intercept(unlimited, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        Assert.Equal(verdictUnlimited, verdictNarrow);
    }

    [Fact]
    public void NoEscapeRange_Seeker_Gimbal_Is_In_The_Memo_Key()
    {
        // F1: the gate's fly-out reads the seeker cone, so the gimbal limit is
        // integration-relevant - the memo's type hash must include it, or two types
        // identical except for the gimbal would share a cache entry and the first
        // caller's fly-out would win. (Only the energy-model types reach the memoized
        // integration - the legacy types return the closed-form estimate above it.)
        // Geometry: a launch 0.45 rad (26°) off the line of sight - the smallest
        // launch-aspect class that still puts the target outside a ~20° gimbal, and a
        // shallow tail chase the energy model can still win (the ~95° beam geometry's
        // canonical launch aspect wastes the whole range budget on the initial turn -
        // even an unlimited seeker loses it there). The narrow-gimbal IR missile is
        // blind from launch (26° > 20°) and flies straight past the fleeing target: its
        // no-escape range collapses to the degenerate close-range point the scan's
        // r = 0 always hits. The unlimited seeker turns the 26° onto the target and
        // runs it down inside the missile's range (the standard tail-chase regime -
        // several km). The two must not share an entry.
        var lp = new Vec3(0, 0, 1_000);
        var lv = new Vec3(0, 850, 0); // the launcher flies north
        const double launchAspect = 0.454; // rad: the LOS bearing off the launcher's nose
        var los = new Vec3(Math.Sin(launchAspect), Math.Cos(launchAspect), 0);
        var tp = lp + los * 5_000;  // the target 5 km ahead-right
        var tv = los * 300;         // fleeing along the LOS (a near-radial tail chase)
        var weather = Weather.Clear();
        var narrow = EnergyType(gimbalLimit: 0.35);
        var unlimited = EnergyType();
        var rNarrow = MissileEnvelope.NoEscapeRange(narrow, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        var rUnlimited = MissileEnvelope.NoEscapeRange(unlimited, lp, lv, tp, tv, MissileEnvelope.EvadeReactionTime, weather);
        Assert.True(rUnlimited > rNarrow,
            $"a beam-blind seeker must not share the curving seeker's cache entry (narrow={rNarrow}, unlimited={rUnlimited})");
    }

    [Fact]
    public void MaxRange_Is_Deterministic()
    {
        var t = EnergyType();
        var r1 = MissileEnvelope.MaxRange(t, 1_000, 850, 5_000, Weather.Clear());
        var r2 = MissileEnvelope.MaxRange(t, 1_000, 850, 5_000, Weather.Clear());
        Assert.Equal(r1, r2);
    }
}

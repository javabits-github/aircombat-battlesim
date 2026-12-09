using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the missile energy model (T2.1): the boost/sustain/coast kinematics in
/// <see cref="MissileKinematics"/>. These test the pure functions in isolation (no RNG, no
/// simulation) so the model's physics is verified directly: mass flow, thrust, drag (with a
/// Mach factor), the aero-g limit, the speed integration, and the physical end condition.
/// </summary>
public class MissileKinematicsTests
{
    /// <summary>A realistic IR missile (AIM-9-like) with the energy-model fields.</summary>
    private static MissileType EnergyType(double proximity = 18) => new()
    {
        Name = "TestIR",
        FoxNumber = 1,
        IsRadarGuided = false,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = proximity,
        SeekerRange = 4_000,
        SeekerError = 15,
        // Energy model (T2.1):
        LaunchMass = 88,
        PropellantMass = 60,
        BoostThrust = 50_000,
        BoostTime = 2.0,
        SustainThrust = 12_000,
        SustainTime = 4.0,
        ReferenceArea = 0.02,
        Cd0 = 0.15,
        ClMax = 3.0,
        LoftAngle = 0.0,
    };

    /// <summary>The same missile without the energy fields (the legacy constant-speed model).</summary>
    private static MissileType LegacyType() => new()
    {
        Name = "TestIR",
        FoxNumber = 1,
        IsRadarGuided = false,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = 18,
        SeekerRange = 4_000,
        SeekerError = 15,
    };

    /// <summary>
    /// The same missile as <see cref="EnergyType"/> but <b>radar-guided</b> (T4.3(d)):
    /// every energy-model field verbatim, only the seeker differs — so a no-escape-range
    /// comparison between the two isolates the gate's defender notch phase (the live
    /// pilot notches a radar missile, not an IR one) from any motor/turn difference.
    /// </summary>
    private static MissileType RadarType(double proximity = 18) => new()
    {
        Name = "TestARH",
        FoxNumber = 3,
        IsRadarGuided = true,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = proximity,
        SeekerRange = 4_000,
        SeekerError = 15,
        // Energy model (T2.1): identical to EnergyType.
        LaunchMass = 88,
        PropellantMass = 60,
        BoostThrust = 50_000,
        BoostTime = 2.0,
        SustainThrust = 12_000,
        SustainTime = 4.0,
        ReferenceArea = 0.02,
        Cd0 = 0.15,
        ClMax = 3.0,
        LoftAngle = 0.0,
    };

    private static Missile NewMissile(MissileType type, Vec3 pos, Vec3 vel) => new(1)
    {
        Type = type,
        LauncherId = 0,
        Faction = Faction.Blue,
        Pos = pos,
        Vel = vel,
    };

    // --- HasEnergyModel -----------------------------------------------------------

    [Fact]
    public void HasEnergyModel_True_When_Fields_Present() =>
        Assert.True(MissileKinematics.HasEnergyModel(EnergyType()));

    [Fact]
    public void HasEnergyModel_False_When_Fields_Absent() =>
        Assert.False(MissileKinematics.HasEnergyModel(LegacyType()));

    [Fact]
    public void HasEnergyModel_False_If_Any_Field_Zero()
    {
        var t = EnergyType();
        // Each of the four gating fields must be > 0.
        Assert.False(MissileKinematics.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 0, PropellantMass = 60, ReferenceArea = 0.02, Cd0 = 0.15,
        }));
        Assert.False(MissileKinematics.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 0, ReferenceArea = 0.02, Cd0 = 0.15,
        }));
        Assert.False(MissileKinematics.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 60, ReferenceArea = 0, Cd0 = 0.15,
        }));
        Assert.False(MissileKinematics.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 60, ReferenceArea = 0.02, Cd0 = 0,
        }));
    }

    // --- Mass model ---------------------------------------------------------------

    [Fact]
    public void MassAt_LaunchMass_At_Age_Zero() =>
        Assert.Equal(88, MissileKinematics.MassAt(EnergyType(), 0), 3);

    [Fact]
    public void MassAt_DryMass_At_Burnout() =>
        Assert.Equal(88 - 60, MissileKinematics.MassAt(EnergyType(), 6.0), 3); // TotalBurnTime = 2 + 4

    [Fact]
    public void MassAt_Stays_Dry_After_Burnout() =>
        Assert.Equal(28, MissileKinematics.MassAt(EnergyType(), 100), 3);

    [Fact]
    public void MassAt_Decreases_Linearly()
    {
        var t = EnergyType();
        var m0 = MissileKinematics.MassAt(t, 0);
        var mMid = MissileKinematics.MassAt(t, 3.0); // halfway through the 6 s burn
        var mEnd = MissileKinematics.MassAt(t, 6.0);
        Assert.Equal((m0 + mEnd) / 2, mMid, 3);
    }

    // --- Propellant ---------------------------------------------------------------

    [Fact]
    public void PropellantExhausted_False_Before_Burnout() =>
        Assert.False(MissileKinematics.PropellantExhausted(EnergyType(), 5.9));

    [Fact]
    public void PropellantExhausted_True_At_Burnout() =>
        Assert.True(MissileKinematics.PropellantExhausted(EnergyType(), 6.0));

    [Fact]
    public void PropellantExhausted_False_For_Legacy() =>
        Assert.False(MissileKinematics.PropellantExhausted(LegacyType(), 100));

    // --- Thrust model -------------------------------------------------------------

    [Fact]
    public void ThrustAt_Boost_During_Boost() =>
        Assert.Equal(50_000, MissileKinematics.ThrustAt(EnergyType(), 1.0), 3);

    [Fact]
    public void ThrustAt_Sustain_During_Sustain() =>
        Assert.Equal(12_000, MissileKinematics.ThrustAt(EnergyType(), 3.0), 3);

    [Fact]
    public void ThrustAt_Zero_After_Burnout() =>
        Assert.Equal(0, MissileKinematics.ThrustAt(EnergyType(), 10.0), 3);

    [Fact]
    public void ThrustAt_Zero_For_Legacy() =>
        Assert.Equal(0, MissileKinematics.ThrustAt(LegacyType(), 1.0), 3);

    // --- Atmosphere ---------------------------------------------------------------

    [Fact]
    public void SpeedOfSound_SeaLevel() =>
        Assert.InRange(MissileKinematics.SpeedOfSound(0), 339, 341);

    [Fact]
    public void SpeedOfSound_Falls_With_Altitude_In_Troposphere() =>
        Assert.True(MissileKinematics.SpeedOfSound(10_000) < MissileKinematics.SpeedOfSound(0));

    [Fact]
    public void SpeedOfSound_Constant_Above_Tropopause() =>
        Assert.Equal(MissileKinematics.SpeedOfSound(11_000), MissileKinematics.SpeedOfSound(20_000), 3);

    // --- Drag ---------------------------------------------------------------------

    [Fact]
    public void Drag_Increases_With_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var dSlow = MissileKinematics.Drag(t, 300, 0, 0, weather, 1.0);
        var dFast = MissileKinematics.Drag(t, 800, 0, 0, weather, 1.0);
        Assert.True(dFast > dSlow, $"Expected drag to increase with speed (slow={dSlow}, fast={dFast})");
    }

    [Fact]
    public void Drag_Increases_With_LoadFactor()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var dStraight = MissileKinematics.Drag(t, 800, 0, 0, weather, 1.0);
        var dTurn = MissileKinematics.Drag(t, 800, 0, 0, weather, 30.0);
        Assert.True(dTurn > dStraight, $"Expected induced drag to increase with load (straight={dStraight}, turn={dTurn})");
    }

    [Fact]
    public void Drag_Higher_At_Supersonic_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        // Subsonic (Mach ~0.88) vs supersonic (Mach ~2.5) at the same altitude.
        var dSub = MissileKinematics.Drag(t, 300, 0, 0, weather, 1.0);
        var dSuper = MissileKinematics.Drag(t, 850, 0, 0, weather, 1.0);
        // The wave-drag factor more than doubles the zero-lift drag above Mach 1.
        Assert.True(dSuper / (300 * 300) > dSub / (850 * 850) * 1.5,
            "Expected the supersonic drag (per q) to be higher than the subsonic drag");
    }

    [Fact]
    public void Drag_Zero_For_Legacy() =>
        Assert.Equal(0, MissileKinematics.Drag(LegacyType(), 800, 0, 0, Weather.Clear(), 1.0), 3);

    [Fact]
    public void Drag_Falls_With_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        // T4.1a: the drag is evaluated at the current altitude, so thinner air at height means
        // less dynamic pressure and so less drag at the same speed. This is what makes a
        // climbing (lofted) shot fly into thinner air and out-range a level one.
        var dLow = MissileKinematics.Drag(t, 800, 0, 0, weather, 1.0);
        var dHigh = MissileKinematics.Drag(t, 800, 10_000, 0, weather, 1.0);
        Assert.True(dHigh < dLow, $"Expected the drag to fall with altitude (low={dLow}, high={dHigh})");
    }

    [Fact]
    public void Drag_Lighter_Missile_Has_Less_Induced_Drag()
    {
        var t = EnergyType(); // LaunchMass 88, PropellantMass 60 → dry 28 after the 6 s burn
        var weather = Weather.Clear();
        // T4.1a: the lift estimate uses the missile's current mass. At high speed and low
        // altitude the dynamic pressure is high, so the lift coefficient for a given load
        // factor sits below ClMax and the mass matters: the same load needs less lift (a
        // lower cl) on a lighter missile, so it pays less induced drag than at launch mass.
        var dLaunch = MissileKinematics.Drag(t, 800, 0, 0, weather, 30.0);  // at launch mass (88)
        var dDry = MissileKinematics.Drag(t, 800, 0, 100, weather, 30.0);   // after burnout (28)
        Assert.True(dDry < dLaunch, $"Expected the lighter (post-burnout) missile to pay less induced drag (launch={dLaunch}, dry={dDry})");
    }

    // --- Wave-drag shape (T4.1a) --------------------------------------------------

    [Fact]
    public void WaveDrag_Zero_Below_Mach_0p8() =>
        Assert.Equal(0.0, MissileKinematics.WaveDragFraction(0.7), 9);

    [Fact]
    public void WaveDrag_Peaks_Near_Mach_1p1() =>
        Assert.Equal(1.0, MissileKinematics.WaveDragFraction(1.1), 2);

    [Fact]
    public void WaveDrag_Decays_To_Plateau_Above_Mach_2p5()
    {
        // The key physical feature: the wave drag decays from the transonic peak to a
        // 1.5× Cd0 plateau (fraction 0.5) well above Mach 1 and holds there.
        Assert.InRange(MissileKinematics.WaveDragFraction(2.5), 0.49, 0.51);
        Assert.InRange(MissileKinematics.WaveDragFraction(3.0), 0.49, 0.51);
        Assert.InRange(MissileKinematics.WaveDragFraction(4.0), 0.49, 0.51);
    }

    [Fact]
    public void WaveDrag_Peak_Exceeds_Plateau()
    {
        // The supersonic coast (Mach 2+) pays less wave drag than the transonic peak — this
        // is what lets a fast missile keep enough speed to track its target in the terminal
        // phase instead of bleeding to a crawl on a long coast.
        var peak = MissileKinematics.WaveDragFraction(1.1);
        var plateau = MissileKinematics.WaveDragFraction(3.0);
        Assert.True(peak > plateau, $"Expected the peak ({peak}) to exceed the plateau ({plateau})");
    }

    // --- Available aero g ---------------------------------------------------------

    [Fact]
    public void AeroG_Design_Limit_For_Legacy() =>
        Assert.Equal(45, MissileKinematics.AeroG(LegacyType(), 850, 0, 0, Weather.Clear()), 3);

    [Fact]
    public void AeroG_Falls_With_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var gSea = MissileKinematics.AeroG(t, 850, 0, 0, weather);
        var gHigh = MissileKinematics.AeroG(t, 850, 10_000, 0, weather);
        Assert.True(gHigh < gSea, $"Expected aero g to fall with altitude (sea={gSea}, high={gHigh})");
    }

    [Fact]
    public void AeroG_Falls_With_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var gFast = MissileKinematics.AeroG(t, 850, 0, 0, weather);
        var gSlow = MissileKinematics.AeroG(t, 300, 0, 0, weather);
        Assert.True(gSlow < gFast, $"Expected aero g to fall with speed (slow={gSlow}, fast={gFast})");
    }

    [Fact]
    public void AeroG_Lighter_Missile_Has_More_Available_G()
    {
        var t = EnergyType(); // LaunchMass 88, PropellantMass 60 → dry 28 after the 6 s burn
        var weather = Weather.Clear();
        // T4.1a: the available aero g is q·S·ClMax/(m·g₀) with the missile's current mass, so
        // a lighter (post-burnout) missile is supported by more g at the same speed/altitude.
        var gLaunch = MissileKinematics.AeroG(t, 800, 0, 0, weather);   // at launch mass (88)
        var gDry = MissileKinematics.AeroG(t, 800, 0, 100, weather);    // after burnout (28)
        Assert.True(gDry > gLaunch, $"Expected the lighter (post-burnout) missile to sustain more g (launch={gLaunch}, dry={gDry})");
    }

    // --- Speed integration --------------------------------------------------------

    [Fact]
    public void StepSpeed_Accelerates_Under_Thrust()
    {
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 300, 0));
        var v0 = m.Speed;
        MissileKinematics.StepSpeed(m, 0.1, Weather.Clear());
        Assert.True(m.Speed > v0, $"Expected the missile to accelerate under thrust (v0={v0}, v1={m.Speed})");
    }

    [Fact]
    public void StepSpeed_Decelerates_Under_Drag_After_Burnout()
    {
        // A missile past burnout (age > TotalBurnTime) with no thrust decays under drag.
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        m.Age = 10.0; // past the 6 s burn
        var v0 = m.Speed;
        MissileKinematics.StepSpeed(m, 0.1, Weather.Clear());
        Assert.True(m.Speed < v0, $"Expected the missile to decay under drag (v0={v0}, v1={m.Speed})");
    }

    [Fact]
    public void StepSpeed_Caps_At_Design_Speed()
    {
        // A missile with a lot of thrust and low drag would accelerate past the design
        // speed, but the model caps it at the design value.
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 1_000, 0));
        m.Age = 0; // in the boost phase (high thrust)
        MissileKinematics.StepSpeed(m, 1.0, Weather.Clear());
        Assert.True(m.Speed <= EnergyType().Speed + 1e-6, $"Speed exceeded the design cap: {m.Speed}");
    }

    [Fact]
    public void StepSpeed_Preserves_Direction()
    {
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(300, 400, 0));
        var dir0 = m.Vel.Normalized;
        MissileKinematics.StepSpeed(m, 0.1, Weather.Clear());
        var dir1 = m.Vel.Normalized;
        Assert.True((dir0 - dir1).Length < 1e-9, "StepSpeed must not change the velocity direction");
    }

    [Fact]
    public void StepSpeed_NoOp_For_Legacy()
    {
        var m = NewMissile(LegacyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        var v0 = m.Speed;
        var vel0 = m.Vel;
        MissileKinematics.StepSpeed(m, 0.1, Weather.Clear());
        Assert.Equal(v0, m.Speed, 9);
        Assert.Equal(vel0, m.Vel);
    }

    // --- End condition ------------------------------------------------------------

    [Fact]
    public void IsExhausted_False_For_Legacy() =>
        Assert.False(MissileKinematics.IsExhausted(NewMissile(LegacyType(), Vec3.Zero, new Vec3(0, 100, 0))));

    [Fact]
    public void IsExhausted_True_When_Propellant_Gone_And_Slow()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 100, 0)); // below the 120 m/s floor
        m.Age = 10.0; // past the 6 s burn
        Assert.True(MissileKinematics.IsExhausted(m));
    }

    [Fact]
    public void IsExhausted_False_If_Still_Fast()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 500, 0)); // above the floor
        m.Age = 10.0; // past the burn, but still fast
        Assert.False(MissileKinematics.IsExhausted(m));
    }

    [Fact]
    public void IsExhausted_False_If_Propellant_Remains()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 100, 0)); // below the floor
        m.Age = 1.0; // still in the boost (propellant remains)
        Assert.False(MissileKinematics.IsExhausted(m));
    }

    // --- Determinism --------------------------------------------------------------

    [Fact]
    public void StepSpeed_Is_Deterministic()
    {
        // Two identical missiles stepped with the same inputs must end up identical (no RNG).
        var m1 = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        var m2 = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        for (var i = 0; i < 100; i++)
        {
            MissileKinematics.StepSpeed(m1, 0.1, Weather.Clear());
            MissileKinematics.StepSpeed(m2, 0.1, Weather.Clear());
        }
        Assert.Equal(m1.Vel, m2.Vel);
    }

    // --- Launch envelope (T2.1b) ----------------------------------------------------

    [Fact]
    public void MaxRange_Positive_And_Bounded()
    {
        var r = MissileKinematics.MaxRange(EnergyType(), 1_000, 850, 1_000, Weather.Clear());
        Assert.True(r > 0, $"Expected a positive range (got {r})");
        Assert.True(r < 100_000, $"Expected a bounded range (got {r})");
    }

    [Fact]
    public void MaxRange_Decreases_With_Target_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rLow = MissileKinematics.MaxRange(t, 1_000, 850, 1_000, weather);  // level
        var rHigh = MissileKinematics.MaxRange(t, 1_000, 850, 8_000, weather); // climbing to a high target
        Assert.True(rHigh < rLow, $"Expected the range to decrease for a higher target (low={rLow}, high={rHigh})");
    }

    [Fact]
    public void MaxRange_Increases_With_Launch_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rSlow = MissileKinematics.MaxRange(t, 1_000, 500, 1_000, weather);
        var rFast = MissileKinematics.MaxRange(t, 1_000, 1_000, 1_000, weather);
        Assert.True(rFast > rSlow, $"Expected the range to increase with launch speed (slow={rSlow}, fast={rFast})");
    }

    /// <summary>
    /// The standard gate geometry (T4.1b): the launcher at (0, 0, 1000) flying level north
    /// at 850 m/s — the missile inherits exactly this state.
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
        var rmax = MissileKinematics.MaxRange(t, 1_000, 850, 1_000, weather);
        // A tail-chase (fleeing directly away): after the evade reflex the target breaks to
        // the beam and descends, and the missile must turn to track it — the turn losses
        // shrink the no-escape range below the missile's max range.
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        var rne = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, weather);
        Assert.True(rne < rmax, $"Expected the no-escape range to be less than the max range for a fleeing target (rne={rne}, rmax={rmax})");
    }

    [Fact]
    public void NoEscapeRange_Stationary_Target_Nearly_MaxRange()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var rmax = MissileKinematics.MaxRange(t, 1_000, 850, 1_000, weather);
        // A stationary target on the launcher's nose cannot break away, and the missile is
        // already aimed at it (it launches along the nose): the no-escape range is the max
        // range up to the coarse integration's error.
        var (lp, lv) = Launcher();
        var (tp, _) = TailChaseTarget(0);
        var rne = MissileKinematics.NoEscapeRange(t, lp, lv, tp, Vec3.Zero, MissileKinematics.EvadeReactionTime, weather);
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
        // would otherwise reach farther — a maneuvering target is harder than a stationary one.
        var rneStationary = MissileKinematics.NoEscapeRange(t, lp, lv, tpS, Vec3.Zero, MissileKinematics.EvadeReactionTime, weather);
        var rneCrossing = MissileKinematics.NoEscapeRange(t, lp, lv, tpC, tvC, MissileKinematics.EvadeReactionTime, weather);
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
        var w = MissileKinematics.NoEscapeRange(wide, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, Weather.Clear());
        var n = MissileKinematics.NoEscapeRange(narrow, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, Weather.Clear());
        Assert.True(w > n, $"a 400 m fuze must extend the no-escape range (wide={w}, narrow={n})");
    }

    [Fact]
    public void NoEscapeRange_HeadOn_Target_Turns_Cold_Not_Into_The_Missile()
    {
        // The escape-direction fix (T4.1b). A head-on target (closing) is not a stationary
        // target: after the reflex it turns cold *directly away from the missile* (the live
        // DoEvade fallback), so the missile has to reverse the geometry and the no-escape
        // range is a fraction of the stationary case. An earlier draft flew the no-out-turn
        // branch straight on its current heading — for a head-on target that flew *into* the
        // missile, blessing 76–86 km shots that the fly-out could never make.
        var t = EnergyType();
        var weather = Weather.Clear();
        var (lp, lv) = Launcher();
        var (tpS, _) = TailChaseTarget(0);          // stationary, on the nose
        var tpHead = new Vec3(0, 30_000, 1_000);     // ahead, head-on
        var tvHead = new Vec3(0, -300, 0);           // closing at 300 m/s
        var rneStationary = MissileKinematics.NoEscapeRange(t, lp, lv, tpS, Vec3.Zero, MissileKinematics.EvadeReactionTime, weather);
        var rneHeadOn = MissileKinematics.NoEscapeRange(t, lp, lv, tpHead, tvHead, MissileKinematics.EvadeReactionTime, weather);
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
        var rneSlow = MissileKinematics.NoEscapeRange(t, lp, lv, tpSlow, tvSlow, MissileKinematics.EvadeReactionTime, weather);
        var rneFast = MissileKinematics.NoEscapeRange(t, lp, lv, tpFast, tvFast, MissileKinematics.EvadeReactionTime, weather);
        Assert.True(rneFast < rneSlow, $"Expected a faster crossing target to shrink the no-escape range more (slow={rneSlow}, fast={rneFast})");
    }

    [Fact]
    public void MaxRange_Legacy_Returns_Scalar() =>
        Assert.Equal(28_000, MissileKinematics.MaxRange(LegacyType(), 1_000, 850, 1_000, Weather.Clear()), 3);

    [Fact]
    public void NoEscapeRange_Legacy_Scales_With_Fleeing()
    {
        // The legacy no-escape range is MaxRange * (1 - fleeing/Speed). The target speed and
        // reaction time are ignored for a legacy (non-energy-model) missile.
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(425); // fleeing at half the missile's design speed
        var rne = MissileKinematics.NoEscapeRange(LegacyType(), lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, Weather.Clear());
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
        var rneShort = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, 0.5, weather);
        var rneLong = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, 1.5, weather);
        Assert.True(rneLong > rneShort, $"Expected a longer evade reflex to grow the no-escape range in a tail chase (short={rneShort}, long={rneLong})");
    }

    [Fact]
    public void NoEscapeRange_Guidance_Flag_Is_In_The_Memo_Key()
    {
        // Regression (T4.3(d)): the defender profile branches on the seeker type — a
        // radar-guided missile is notched first (the beam held level for the Notch safety
        // cap, the live Notch law), an IR one breaks immediately (the plain Break phase).
        // The memo's type hash must include the guidance flag, or two types identical
        // except for the seeker would share a cache entry and the first caller's defender
        // profile would win. The two profiles differ, so their no-escape ranges must too.
        // Measured on the standard gate geometry (tail chase, 1 km — below the combat
        // altitude floor, so both profiles are level and the difference is the beam-phase
        // length: 3.5 s vs 6.5 s): the longer beam hold keeps the target inside the
        // missile's closing zone longer before its cold turn, so the notch profile is
        // tracked more easily in the gate's coarse model (radar ≈ 6.5 km vs IR ≈ 4.5 km).
        // (The gate keeps the coarse lead-point predictor — the live fly-out's PN defeat
        // at the beam is not mirrored here; the gate is a launch filter, T4.3(a) boundary.)
        var ir = EnergyType();
        var radar = RadarType();
        var (lp, lv) = Launcher();
        var (tp, tv) = TailChaseTarget(300);
        var rIr = MissileKinematics.NoEscapeRange(ir, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, Weather.Clear());
        var rRadar = MissileKinematics.NoEscapeRange(radar, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, Weather.Clear());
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
        var r1 = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, weather);
        var r2 = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, weather);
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
        // so a mutated catalog (halved motor — the T4.1f mutation check) never reads a stale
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
        var rne = MissileKinematics.NoEscapeRange(t, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, weather);
        var rneMutated = MissileKinematics.NoEscapeRange(mutated, lp, lv, tp, tv, MissileKinematics.EvadeReactionTime, weather);
        Assert.True(rneMutated < rne, $"Expected a halved motor to shorten the no-escape range (mutated={rneMutated}, base={rne})");
    }

    [Fact]
    public void MaxRange_Is_Deterministic()
    {
        var t = EnergyType();
        var r1 = MissileKinematics.MaxRange(t, 1_000, 850, 5_000, Weather.Clear());
        var r2 = MissileKinematics.MaxRange(t, 1_000, 850, 5_000, Weather.Clear());
        Assert.Equal(r1, r2);
    }
}

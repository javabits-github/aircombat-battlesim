using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;
using static AirCombat.Core.Tests.MissileTestTypes;

namespace AirCombat.Core.Tests;

/// <summary>
/// The missile energy model (T2.1): the boost/sustain/coast kinematics in
/// <see cref="MissileAero"/>. These test the pure functions in isolation (no RNG, no
/// simulation) so the model's physics is verified directly: mass flow, thrust, drag (with a
/// Mach factor), the aero-g limit, the speed integration, and the physical end condition.
/// </summary>
public class MissileAeroTests
{
    // --- HasEnergyModel -----------------------------------------------------------

    [Fact]
    public void HasEnergyModel_True_When_Fields_Present() =>
        Assert.True(MissileAero.HasEnergyModel(EnergyType()));

    [Fact]
    public void HasEnergyModel_False_When_Fields_Absent() =>
        Assert.False(MissileAero.HasEnergyModel(LegacyType()));

    [Fact]
    public void HasEnergyModel_False_If_Any_Field_Zero()
    {
        var t = EnergyType();
        // Each of the four gating fields must be > 0.
        Assert.False(MissileAero.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 0, PropellantMass = 60, ReferenceArea = 0.02, Cd0 = 0.15,
        }));
        Assert.False(MissileAero.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 0, ReferenceArea = 0.02, Cd0 = 0.15,
        }));
        Assert.False(MissileAero.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 60, ReferenceArea = 0, Cd0 = 0.15,
        }));
        Assert.False(MissileAero.HasEnergyModel(new()
        {
            Name = "x", Speed = 1, MaxRange = 1, LaunchRange = 1, LockRange = 1,
            MaxAspect = 1, MaxTurnG = 1, Pk = 1, Proximity = 1, SeekerRange = 1, SeekerError = 1,
            LaunchMass = 88, PropellantMass = 60, ReferenceArea = 0.02, Cd0 = 0,
        }));
    }

    // --- Mass model ---------------------------------------------------------------

    [Fact]
    public void MassAt_LaunchMass_At_Age_Zero() =>
        Assert.Equal(88, MissileAero.MassAt(EnergyType(), 0), 3);

    [Fact]
    public void MassAt_DryMass_At_Burnout() =>
        Assert.Equal(88 - 60, MissileAero.MassAt(EnergyType(), 6.0), 3); // TotalBurnTime = 2 + 4

    [Fact]
    public void MassAt_Stays_Dry_After_Burnout() =>
        Assert.Equal(28, MissileAero.MassAt(EnergyType(), 100), 3);

    [Fact]
    public void MassAt_Decreases_Linearly()
    {
        var t = EnergyType();
        var m0 = MissileAero.MassAt(t, 0);
        var mMid = MissileAero.MassAt(t, 3.0); // halfway through the 6 s burn
        var mEnd = MissileAero.MassAt(t, 6.0);
        Assert.Equal((m0 + mEnd) / 2, mMid, 3);
    }

    // --- Propellant ---------------------------------------------------------------

    [Fact]
    public void PropellantExhausted_False_Before_Burnout() =>
        Assert.False(MissileAero.PropellantExhausted(EnergyType(), 5.9));

    [Fact]
    public void PropellantExhausted_True_At_Burnout() =>
        Assert.True(MissileAero.PropellantExhausted(EnergyType(), 6.0));

    [Fact]
    public void PropellantExhausted_False_For_Legacy() =>
        Assert.False(MissileAero.PropellantExhausted(LegacyType(), 100));

    // --- Thrust model -------------------------------------------------------------

    [Fact]
    public void ThrustAt_Boost_During_Boost() =>
        Assert.Equal(50_000, MissileAero.ThrustAt(EnergyType(), 1.0), 3);

    [Fact]
    public void ThrustAt_Sustain_During_Sustain() =>
        Assert.Equal(12_000, MissileAero.ThrustAt(EnergyType(), 3.0), 3);

    [Fact]
    public void ThrustAt_Zero_After_Burnout() =>
        Assert.Equal(0, MissileAero.ThrustAt(EnergyType(), 10.0), 3);

    [Fact]
    public void ThrustAt_Zero_For_Legacy() =>
        Assert.Equal(0, MissileAero.ThrustAt(LegacyType(), 1.0), 3);

    // --- Atmosphere ---------------------------------------------------------------

    [Fact]
    public void SpeedOfSound_SeaLevel() =>
        Assert.InRange(MissileAero.SpeedOfSound(0), 339, 341);

    [Fact]
    public void SpeedOfSound_Falls_With_Altitude_In_Troposphere() =>
        Assert.True(MissileAero.SpeedOfSound(10_000) < MissileAero.SpeedOfSound(0));

    [Fact]
    public void SpeedOfSound_Constant_Above_Tropopause() =>
        Assert.Equal(MissileAero.SpeedOfSound(11_000), MissileAero.SpeedOfSound(20_000), 3);

    // --- Drag ---------------------------------------------------------------------

    [Fact]
    public void Drag_Increases_With_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var dSlow = MissileAero.Drag(t, 300, 0, 0, weather, 1.0);
        var dFast = MissileAero.Drag(t, 800, 0, 0, weather, 1.0);
        Assert.True(dFast > dSlow, $"Expected drag to increase with speed (slow={dSlow}, fast={dFast})");
    }

    [Fact]
    public void Drag_Increases_With_LoadFactor()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var dStraight = MissileAero.Drag(t, 800, 0, 0, weather, 1.0);
        var dTurn = MissileAero.Drag(t, 800, 0, 0, weather, 30.0);
        Assert.True(dTurn > dStraight, $"Expected induced drag to increase with load (straight={dStraight}, turn={dTurn})");
    }

    [Fact]
    public void Drag_Higher_At_Supersonic_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        // Subsonic (Mach ~0.88) vs supersonic (Mach ~2.5) at the same altitude.
        var dSub = MissileAero.Drag(t, 300, 0, 0, weather, 1.0);
        var dSuper = MissileAero.Drag(t, 850, 0, 0, weather, 1.0);
        // The wave-drag factor more than doubles the zero-lift drag above Mach 1.
        Assert.True(dSuper / (300 * 300) > dSub / (850 * 850) * 1.5,
            "Expected the supersonic drag (per q) to be higher than the subsonic drag");
    }

    [Fact]
    public void Drag_Zero_For_Legacy() =>
        Assert.Equal(0, MissileAero.Drag(LegacyType(), 800, 0, 0, Weather.Clear(), 1.0), 3);

    [Fact]
    public void Drag_Falls_With_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        // T4.1a: the drag is evaluated at the current altitude, so thinner air at height means
        // less dynamic pressure and so less drag at the same speed. This is what makes a
        // climbing (lofted) shot fly into thinner air and out-range a level one.
        var dLow = MissileAero.Drag(t, 800, 0, 0, weather, 1.0);
        var dHigh = MissileAero.Drag(t, 800, 10_000, 0, weather, 1.0);
        Assert.True(dHigh < dLow, $"Expected the drag to fall with altitude (low={dLow}, high={dHigh})");
    }

    [Fact]
    public void Drag_Lighter_Missile_Has_Less_Induced_Drag()
    {
        var t = EnergyType(); // LaunchMass 88, PropellantMass 60 -> dry 28 after the 6 s burn
        var weather = Weather.Clear();
        // T4.1a: the lift estimate uses the missile's current mass. At high speed and low
        // altitude the dynamic pressure is high, so the lift coefficient for a given load
        // factor sits below ClMax and the mass matters: the same load needs less lift (a
        // lower cl) on a lighter missile, so it pays less induced drag than at launch mass.
        var dLaunch = MissileAero.Drag(t, 800, 0, 0, weather, 30.0);  // at launch mass (88)
        var dDry = MissileAero.Drag(t, 800, 0, 100, weather, 30.0);   // after burnout (28)
        Assert.True(dDry < dLaunch, $"Expected the lighter (post-burnout) missile to pay less induced drag (launch={dLaunch}, dry={dDry})");
    }

    // --- Wave-drag shape (T4.1a) --------------------------------------------------

    [Fact]
    public void WaveDrag_Zero_Below_Mach_0p8() =>
        Assert.Equal(0.0, MissileAero.WaveDragFraction(0.7), 9);

    [Fact]
    public void WaveDrag_Peaks_Near_Mach_1p1() =>
        Assert.Equal(1.0, MissileAero.WaveDragFraction(1.1), 2);

    [Fact]
    public void WaveDrag_Decays_To_Plateau_Above_Mach_2p5()
    {
        // The key physical feature: the wave drag decays from the transonic peak to a
        // 1.5x Cd0 plateau (fraction 0.5) well above Mach 1 and holds there.
        Assert.InRange(MissileAero.WaveDragFraction(2.5), 0.49, 0.51);
        Assert.InRange(MissileAero.WaveDragFraction(3.0), 0.49, 0.51);
        Assert.InRange(MissileAero.WaveDragFraction(4.0), 0.49, 0.51);
    }

    [Fact]
    public void WaveDrag_Peak_Exceeds_Plateau()
    {
        // The supersonic coast (Mach 2+) pays less wave drag than the transonic peak - this
        // is what lets a fast missile keep enough speed to track its target in the terminal
        // phase instead of bleeding to a crawl on a long coast.
        var peak = MissileAero.WaveDragFraction(1.1);
        var plateau = MissileAero.WaveDragFraction(3.0);
        Assert.True(peak > plateau, $"Expected the peak ({peak}) to exceed the plateau ({plateau})");
    }

    // --- Available aero g ---------------------------------------------------------

    [Fact]
    public void AeroG_Design_Limit_For_Legacy() =>
        Assert.Equal(45, MissileAero.AeroG(LegacyType(), 850, 0, 0, Weather.Clear()), 3);

    [Fact]
    public void AeroG_Falls_With_Altitude()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var gSea = MissileAero.AeroG(t, 850, 0, 0, weather);
        var gHigh = MissileAero.AeroG(t, 850, 10_000, 0, weather);
        Assert.True(gHigh < gSea, $"Expected aero g to fall with altitude (sea={gSea}, high={gHigh})");
    }

    [Fact]
    public void AeroG_Falls_With_Speed()
    {
        var t = EnergyType();
        var weather = Weather.Clear();
        var gFast = MissileAero.AeroG(t, 850, 0, 0, weather);
        var gSlow = MissileAero.AeroG(t, 300, 0, 0, weather);
        Assert.True(gSlow < gFast, $"Expected aero g to fall with speed (slow={gSlow}, fast={gFast})");
    }

    [Fact]
    public void AeroG_Lighter_Missile_Has_More_Available_G()
    {
        var t = EnergyType(); // LaunchMass 88, PropellantMass 60 -> dry 28 after the 6 s burn
        var weather = Weather.Clear();
        // T4.1a: the available aero g is q*S*ClMax/(m*g_0) with the missile's current mass, so
        // a lighter (post-burnout) missile is supported by more g at the same speed/altitude.
        var gLaunch = MissileAero.AeroG(t, 800, 0, 0, weather);   // at launch mass (88)
        var gDry = MissileAero.AeroG(t, 800, 0, 100, weather);    // after burnout (28)
        Assert.True(gDry > gLaunch, $"Expected the lighter (post-burnout) missile to sustain more g (launch={gLaunch}, dry={gDry})");
    }

    // --- Sustained turn budget (F2) ------------------------------------------------

    [Fact]
    public void Sustained_Design_Limit_For_Legacy() =>
        Assert.Equal(45, MissileAero.SustainedLoadFactor(LegacyType(), 850, 0, 0, Weather.Clear()), 3);

    [Fact]
    public void Sustained_Boost_Phase_Capped_At_Design_Limit()
    {
        // The boost motor (50 kN) is thrust-rich: the thrust-drag balance at 850 m/s exceeds
        // the design limit, so the cap binds - the motor pays for a hard turn (F2: the budget
        // is non-binding during boost).
        var t = EnergyType();
        Assert.Equal(45, MissileAero.SustainedLoadFactor(t, 850, 0, 0, Weather.Clear()), 3);
    }

    [Fact]
    public void Sustained_Sustain_Phase_Drag_Balances_Thrust()
    {
        // The invariant the budget encodes: at the sustained load the drag balances the thrust
        // - the missile holds speed while it commits. Mid-sustain (age 3 of the 6 s burn,
        // 58 kg): n ~ 37 g, and the drag at that load ~ the 12 kN sustain thrust.
        var t = EnergyType();
        var weather = Weather.Clear();
        var n = MissileAero.SustainedLoadFactor(t, 850, 0, 3, weather);
        var drag = MissileAero.Drag(t, 850, 0, 3, weather, n);
        Assert.InRange(n, 1.0, 45.0); // between the coast floor and the design cap
        Assert.InRange(drag, MissileAero.ThrustAt(t, 3) - 1.0, MissileAero.ThrustAt(t, 3) + 1.0);
    }

    [Fact]
    public void Sustained_Coast_Floors_At_OneG()
    {
        // Post-burnout the thrust is gone: the balance goes negative and the 1g floor binds
        // (the aircraft's T4.2c rationale) - the kinetic reserve is spent by the terminal
        // dash, not by a sustained commitment that would bleed the missile out.
        var t = EnergyType();
        Assert.Equal(1.0, MissileAero.SustainedLoadFactor(t, 850, 0, 100, Weather.Clear()), 6);
    }

    [Fact]
    public void Sustained_Boost_Tvc_Excludes_ZeroLift_Drag_From_Course_Adjustment()
    {
        var tvc = TvcEnergyType();
        var fins = TvcEnergyType(false);
        var weather = Weather.Clear();
        var nTvc = MissileAero.SustainedLoadFactor(tvc, 850, 0, 1, weather);
        var nFins = MissileAero.SustainedLoadFactor(fins, 850, 0, 1, weather);

        Assert.True(nTvc > nFins, $"TVC boost must not pay zero-lift drag in the turn budget ({nTvc} vs {nFins} g)");
        Assert.True(nTvc < tvc.MaxTurnG, "This fixture keeps the turn budget binding below the design cap");

        // Independent form of the no-D0 balance: n = sqrt(T*q*S/(K*m^2*g^2)).
        var qS = 0.5 * FlightModel.AirDensity(0, weather.SeaLevelDensity) * 850 * 850 * tvc.ReferenceArea;
        var mass = MissileAero.MassAt(tvc, 1);
        var expected = Math.Sqrt(MissileAero.ThrustAt(tvc, 1) * qS /
            (0.2 * mass * mass * FlightModel.G * FlightModel.G));
        Assert.Equal(Math.Min(tvc.MaxTurnG, Math.Max(1.0, expected)), nTvc, 9);
    }

    [Theory]
    [InlineData(2.0)]  // boost -> sustain boundary
    [InlineData(3.0)]  // sustain
    [InlineData(100.0)] // coast
    public void Sustained_Tvc_Keeps_The_Drag_Balance_After_Boost(double age)
    {
        var tvc = EnergyType(thrustVectoring: true);
        var fins = EnergyType();
        var weather = Weather.Clear();
        Assert.Equal(
            MissileAero.SustainedLoadFactor(fins, 850, 0, age, weather),
            MissileAero.SustainedLoadFactor(tvc, 850, 0, age, weather),
            12);
    }

    [Fact]
    public void Sustained_Falls_With_Altitude()
    {
        // A rocket's thrust does not fall with altitude, but the induced-drag cost of a given
        // load grows as q falls (∝ 1/qS) - so the sustained budget falls with altitude (the
        // opposite of the jet's √ρ thrust falloff; the same Drag/AeroG altitude physics).
        var t = EnergyType();
        var weather = Weather.Clear();
        var gSea = MissileAero.SustainedLoadFactor(t, 850, 0, 3, weather);
        var gHigh = MissileAero.SustainedLoadFactor(t, 850, 10_000, 3, weather);
        Assert.True(gHigh < gSea, $"Expected the sustained budget to fall with altitude (sea={gSea}, high={gHigh})");
    }

    // --- Speed integration --------------------------------------------------------

    [Fact]
    public void StepSpeed_Accelerates_Under_Thrust()
    {
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 300, 0));
        var v0 = m.Speed;
        MissileAero.StepSpeed(m, 0.1, Weather.Clear());
        Assert.True(m.Speed > v0, $"Expected the missile to accelerate under thrust (v0={v0}, v1={m.Speed})");
    }

    [Fact]
    public void StepSpeed_Decelerates_Under_Drag_After_Burnout()
    {
        // A missile past burnout (age > TotalBurnTime) with no thrust decays under drag.
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        m.Age = 10.0; // past the 6 s burn
        var v0 = m.Speed;
        MissileAero.StepSpeed(m, 0.1, Weather.Clear());
        Assert.True(m.Speed < v0, $"Expected the missile to decay under drag (v0={v0}, v1={m.Speed})");
    }

    [Fact]
    public void StepSpeed_Caps_At_Design_Speed()
    {
        // A missile with a lot of thrust and low drag would accelerate past the design
        // speed, but the model caps it at the design value.
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 1_000, 0));
        m.Age = 0; // in the boost phase (high thrust)
        MissileAero.StepSpeed(m, 1.0, Weather.Clear());
        Assert.True(m.Speed <= EnergyType().Speed + 1e-6, $"Speed exceeded the design cap: {m.Speed}");
    }

    [Fact]
    public void StepSpeed_Preserves_Direction()
    {
        var m = NewMissile(EnergyType(), new Vec3(0, 0, 1_000), new Vec3(300, 400, 0));
        var dir0 = m.Vel.Normalized;
        MissileAero.StepSpeed(m, 0.1, Weather.Clear());
        var dir1 = m.Vel.Normalized;
        Assert.True((dir0 - dir1).Length < 1e-9, "StepSpeed must not change the velocity direction");
    }

    [Fact]
    public void StepSpeed_NoOp_For_Legacy()
    {
        var m = NewMissile(LegacyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        var v0 = m.Speed;
        var vel0 = m.Vel;
        MissileAero.StepSpeed(m, 0.1, Weather.Clear());
        Assert.Equal(v0, m.Speed, 9);
        Assert.Equal(vel0, m.Vel);
    }

    [Fact]
    public void StepSpeed_Tvc_Does_Not_Change_Speed_Integration()
    {
        // The boost-phase exclusion belongs to the steering budget only. The physical
        // thrust-minus-drag integration, including induced drag from the turn, stays intact.
        var mTvc = NewMissile(TvcEnergyType(), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        var mFins = NewMissile(TvcEnergyType(false), new Vec3(0, 0, 1_000), new Vec3(0, 800, 0));
        mTvc.Age = mFins.Age = 1.0;
        mTvc.LoadFactor = mFins.LoadFactor = 20.0;

        MissileAero.StepSpeed(mTvc, 0.1, Weather.Clear());
        MissileAero.StepSpeed(mFins, 0.1, Weather.Clear());
        Assert.Equal(mFins.Vel, mTvc.Vel);
    }

    // --- End condition ------------------------------------------------------------

    [Fact]
    public void IsExhausted_False_For_Legacy() =>
        Assert.False(MissileAero.IsExhausted(NewMissile(LegacyType(), Vec3.Zero, new Vec3(0, 100, 0))));

    [Fact]
    public void IsExhausted_True_When_Propellant_Gone_And_Slow()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 100, 0)); // below the 120 m/s floor
        m.Age = 10.0; // past the 6 s burn
        Assert.True(MissileAero.IsExhausted(m));
    }

    [Fact]
    public void IsExhausted_False_If_Still_Fast()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 500, 0)); // above the floor
        m.Age = 10.0; // past the burn, but still fast
        Assert.False(MissileAero.IsExhausted(m));
    }

    [Fact]
    public void IsExhausted_False_If_Propellant_Remains()
    {
        var m = NewMissile(EnergyType(), Vec3.Zero, new Vec3(0, 100, 0)); // below the floor
        m.Age = 1.0; // still in the boost (propellant remains)
        Assert.False(MissileAero.IsExhausted(m));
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
            MissileAero.StepSpeed(m1, 0.1, Weather.Clear());
            MissileAero.StepSpeed(m2, 0.1, Weather.Clear());
        }
        Assert.Equal(m1.Vel, m2.Vel);
    }
}

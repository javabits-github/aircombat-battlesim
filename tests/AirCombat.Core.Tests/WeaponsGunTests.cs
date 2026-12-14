using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Gun employment: the fire gate and rate accumulator, the projectile fly-out and
/// swept hits, the W5 aim error, and C2 marginal-hit damage (J1).
/// </summary>
public class WeaponsGunTests
{
    // --- Guns --------------------------------------------------------------------

    [Fact]
    public void Guns_Fire_At_The_Weapons_Rate()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var contact = ContactOn(target, shooter.Pos, SensorType.Visual);

        var before = sim.Bullets.Count;
        sim.Weapons.FireGuns(shooter, contact, 0.1); // 20 rounds/s x 0.1 s = 2 rounds
        Assert.Equal(2, sim.Bullets.Count - before);
    }

    [Fact]
    public void FireGuns_Reports_Whether_Rounds_Were_Fired()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000)); // 500 m ahead, in range
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.FireGuns(shooter, ContactOn(target, shooter.Pos, SensorType.Visual), 0.1),
            "Expected rounds to fire on a target in range");

        var far = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000)); // 5 km ahead, out of range
        sim.Aircraft.Add(far);
        Assert.False(sim.Weapons.FireGuns(shooter, ContactOn(far, shooter.Pos, SensorType.Visual), 0.1),
            "Expected no rounds on a target out of range");
    }

    [Fact]
    public void Gun_Fire_Rate_Accumulates_Over_Ticks()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var contact = ContactOn(target, shooter.Pos, SensorType.Visual);

        // 1 s of firing at 20 rounds/s -> exactly 20 rounds (the fractional accumulator
        // carries over so there is no per-tick rounding bias).
        for (var i = 0; i < 10; i++) sim.Weapons.FireGuns(shooter, contact, 0.1);
        Assert.Equal(20, sim.Bullets.Count);
    }

    [Fact]
    public void Bullet_Hits_When_Its_Path_Crosses_The_Target()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 100));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        // A round aimed straight at the target, moving 1000 m/s toward it.
        var b = new Bullet(sim.NextId())
        {
            Faction = Faction.Blue,
            LauncherId = shooter.Id,
            TargetId = target.Id,
            Pos = new Vec3(0, 0, 8_000),
            Vel = new Vec3(0, 1_000, 0),
            Lifetime = 5,
            Damage = 0.02,
        };
        sim.Bullets.Add(b);

        var integrityBefore = target.Integrity;
        for (var i = 0; i < 20 && b.Alive; i++)
            sim.Weapons.StepBullets(0.1);

        Assert.True(target.Integrity < integrityBefore, "Expected the bullet to damage the target");
    }

    /// <summary>
    /// A test airframe with a full M61A1 gun spec (20 mm, 6000 rpm, 1020 m/s, 130 g):
    /// the modern-cannon end of the T4.2(b) damage scale.
    /// </summary>
    private static AircraftModel M61Model(GunMounting mounting = GunMounting.Nose) => new()
    {
        Name = "M61", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, Tsfc = 0.4288, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        GunCaliber = 20, RoundsPerMinute = 6_000, MuzzleVelocity = 1_020, BurstMass = 0.13,
        GunMounting = mounting,
    };

    [Fact]
    public void A_Spec_D_Gun_Fires_At_Its_Own_Rate()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000),
            new Loadout(gunAmmo: 1_000), model: M61Model());
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var before = sim.Bullets.Count;
        sim.Weapons.FireGuns(shooter, ContactOn(target, shooter.Pos, SensorType.Visual), 0.1);
        // 6000 rpm = 100 rounds/s x 0.1 s = 10 rounds - the spec's rate, not the generic 20/s.
        Assert.Equal(10, sim.Bullets.Count - before);
    }

    [Fact]
    public void A_Spec_D_Gun_Round_Carries_The_Energy_Scaled_Damage()
    {
        var sim = NewSim();
        var model = M61Model();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000),
            new Loadout(gunAmmo: 1_000), model: model);
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var before = sim.Bullets.Count;
        sim.Weapons.FireGuns(shooter, ContactOn(target, shooter.Pos, SensorType.Visual), 0.1);

        // Every round carries the model's energy-scaled damage ...
        Assert.True(sim.Bullets.Count > before, "expected the gun to fire");
        foreach (var b in sim.Bullets.Skip(before))
            Assert.Equal(model.RoundDamage, b.Damage, 9);

        // ... and the M61's 20 mm round carries ~17x the energy of the reference .303,
        // so it does ~17x the generic gun's damage per hit.
        Assert.InRange(model.RoundDamage, 15 * GunPhysics.GenericDamage, 20 * GunPhysics.GenericDamage);
    }

    [Fact]
    public void Gun_Dispersion_Scales_With_Muzzle_Velocity_And_Mounting()
    {
        // The aim-error coefficient: the spec-less (generic) gun is exactly the legacy
        // 0.15; a slower round scatters wider (the target moves off the aim point more
        // while it flies); a wing mount scatters 25% wider still (its barrels are
        // offset from the aim point).
        Assert.Equal(GunPhysics.BaseDispersion, ConvModel().DispersionFactor, 9);
        Assert.Equal(GunPhysics.GenericDamage, ConvModel().RoundDamage, 9);

        var m61 = M61Model();
        var wing = M61Model(GunMounting.Wing);
        var dot303 = new AircraftModel
        {
            Name = ".303", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
            MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
            StallSpeed = 130, FuelCapacity = 3200, Tsfc = 0.4288, FuelReserve = 400,
            MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
            GunCaliber = 7.9, RoundsPerMinute = 7_200, MuzzleVelocity = 715, BurstMass = 0.0158,
        };

        Assert.Equal(m61.DispersionFactor * GunPhysics.WingDispersionFactor, wing.DispersionFactor, 9);
        Assert.True(wing.DispersionFactor > m61.DispersionFactor,
            "a wing-mounted gun must scatter wider than the same gun nose-mounted");
        Assert.True(dot303.DispersionFactor > m61.DispersionFactor,
            "a slower round (715 m/s) must scatter wider than a faster one (1020 m/s)");
    }

    [Fact]
    public void Aim_Error_Grows_Super_Linearly_With_Range()
    {
        // W5 - the WWII gun-Pk suspect (docs/validation.md): the fixed sight cone alone
        // did not degrade with range the way real gunnery does. The lead-error term
        // (1/2*a*tGo^2) makes the second doubling of range cost more error than the first:
        // the impact displacement grows with the square of the round's time of flight.
        const double acc = 0.3, df = 0.17, v = 850;
        var e300 = GunPhysics.AimError(300, acc, df, v);
        var e600 = GunPhysics.AimError(600, acc, df, v);
        var e1200 = GunPhysics.AimError(1200, acc, df, v);
        Assert.True(e300 < e600 && e600 < e1200, "aim error must grow with range");
        Assert.True(e1200 - e600 > e600 - e300,
            $"the second 600 m must cost more error than the first ({e1200 - e600:F1} vs {e600 - e300:F1} m)");
    }

    [Fact]
    public void Aim_Error_Falls_With_Muzzle_Velocity()
    {
        // A faster round arrives sooner (smaller tGo) - less time for the target to
        // maneuver off the lead point - so at the same range and accuracy it carries
        // less lead error and scatters less.
        var slow = GunPhysics.AimError(800, 0.25, 0.15, 800);
        var fast = GunPhysics.AimError(800, 0.25, 0.15, 1100);
        Assert.True(fast < slow,
            $"a faster round must carry less lead error ({fast:F1} vs {slow:F1} m)");
    }

    [Fact]
    public void Aim_Error_Vanishes_At_Full_Accuracy_And_Grows_With_Inaccuracy_And_Cone()
    {
        // Both error sources scale with the shooter's inaccuracy: a fully accurate shot
        // scatters nothing, and a wider sight cone scatters more at the same skill.
        Assert.Equal(0.0, GunPhysics.AimError(800, 1.0, 0.15, 900), 9);
        Assert.True(GunPhysics.AimError(800, 0.5, 0.15, 900) < GunPhysics.AimError(800, 0.1, 0.15, 900),
            "a more accurate shot must scatter less");
        Assert.True(GunPhysics.AimError(800, 0.3, 0.15, 900) < GunPhysics.AimError(800, 0.3, 0.25, 900),
            "a wider sight cone must scatter more");
    }

    // --- C2: marginal-hit damage ----------------------------------------------------

    [Fact]
    public void Marginal_Hit_Factor_Tapers_Linearly_From_The_Lethal_Radius()
    {
        // C2 - the WWII gun-Pk lever (docs/validation.md): a round's damage scales with
        // how close its path actually came. Full inside the lethal radius, tapering
        // linearly to zero at the sweep edge (the detection envelope), clamped beyond.
        Assert.Equal(1.0, GunPhysics.MarginalHitFactor(0.0), 9);
        Assert.Equal(1.0, GunPhysics.MarginalHitFactor(GunPhysics.LethalRadius), 9); // boundary: still full
        Assert.Equal(0.75, GunPhysics.MarginalHitFactor(11.0), 9);                   // (20-11)/(20-8)
        Assert.Equal(0.5, GunPhysics.MarginalHitFactor(14.0), 9);                    // the old p50 hit miss
        Assert.Equal(0.0, GunPhysics.MarginalHitFactor(GunPhysics.SweepRadius), 9);  // boundary: nothing
        Assert.Equal(0.0, GunPhysics.MarginalHitFactor(30.0), 9);                    // clamped past the edge
    }

    [Fact]
    public void Bullet_Marginal_Hit_Deals_Partial_Damage()
    {
        // A round whose path passes 14 m off the target - inside the 20 m sweep, beyond
        // the 8 m lethal radius - resolves as a hit at half the round's damage
        // ((20-14)/(20-8) = 0.5), not the full damage the old model dealt for every
        // path within the sweep.
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, -1_000, 8_000), new Loadout(gunAmmo: 100));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var b = new Bullet(sim.NextId())
        {
            Faction = Faction.Blue,
            LauncherId = shooter.Id,
            TargetId = target.Id,
            Pos = new Vec3(0, 14, 8_000), // a straight line 14 m off the target
            Vel = new Vec3(1_000, 0, 0),
            Lifetime = 5,
            Damage = 0.02,
        };
        sim.Bullets.Add(b);

        var integrityBefore = target.Integrity;
        for (var i = 0; i < 20 && b.Alive; i++)
            sim.Weapons.StepBullets(0.1);

        Assert.False(b.Alive, "the round resolves inside the sweep");
        Assert.Equal(integrityBefore - 0.01, target.Integrity, 9); // 0.02 x 0.5 - half damage
    }

    [Fact]
    public void Bullet_Outside_The_Sweep_Deals_No_Damage()
    {
        // A round that passes 25 m off - beyond the 20 m sweep - never resolves against
        // the target: it expires with the target untouched (unchanged from before C2).
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, -1_000, 8_000), new Loadout(gunAmmo: 100));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        var b = new Bullet(sim.NextId())
        {
            Faction = Faction.Blue,
            LauncherId = shooter.Id,
            TargetId = target.Id,
            Pos = new Vec3(0, 25, 8_000),
            Vel = new Vec3(1_000, 0, 0),
            Lifetime = 2,
            Damage = 0.02,
        };
        sim.Bullets.Add(b);

        var integrityBefore = target.Integrity;
        for (var i = 0; i < 30 && b.Alive; i++)
            sim.Weapons.StepBullets(0.1);

        Assert.False(b.Alive, "the round expires");
        Assert.Equal(integrityBefore, target.Integrity, 9);
    }
}

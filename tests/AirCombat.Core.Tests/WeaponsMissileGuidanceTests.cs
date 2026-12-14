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
/// Missile guidance: the seeker tracks and steers on its own estimate, the g-limit
/// turn authority and energy bleed, lock-loss/pitbull, midcourse no-escape and loft,
/// the active-vs-semi-active illumination dependency, the fire-and-forget quality
/// exemption, and decoy re-acquisition (J1).
/// </summary>
public class WeaponsMissileGuidanceTests
{
    // --- Guidance ----------------------------------------------------------------

    [Fact]
    public void Missile_Guidance_Turns_Toward_The_Target()
    {
        var sim = NewSim();
        // Launch from the map *center* (not a corner): the seeker's small position error
        // makes the missile drift a metre or two, and a corner launch would push it
        // outside the battle area, where X13's bounds check destroys it before it can
        // turn. The target starts *off-axis* - 1.4 km east, 2.3 km north of the launcher
        // (~2.7 km, inside the IR's aspect-scaled seeker lock, T4.3(b)) - a crossing shot
        // the missile must turn onto. (T4.3(a): the old geometry moved
        // the target to the side mid-flight; PN's command scales with the closing speed,
        // so a pure beam aspect - the target due abeam, V_c = 0 - gets no command at all
        // (the honest PN beam weakness T4.3(d) exploits), and a teleported target kicks
        // the seeker's velocity estimate into making the aspect look non-closing. An
        // off-axis closing target from the start is the geometry PN must turn on.)
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(21_400, 22_300, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        var m = Assert.Single(sim.Missiles);

        // Fly out: the seeker holds the off-axis target and the PN command turns the
        // missile east onto it.
        var xBefore = m.Vel.X;
        for (var i = 0; i < 15; i++) sim.Weapons.StepMissiles(0.1);

        Assert.True(m.Vel.X > xBefore,
            $"Expected the missile to turn east toward the off-axis target (Vx {xBefore:F1} -> {m.Vel.X:F1})");
    }

    // --- P3: the seeker keeps up with a turning (evading) target ------------------
    // The whole point of the maneuvering-aware Kalman seeker: against a target that is
    // turning, the missile must still close in and reach the proximity fuse. A
    // constant-velocity seeker lags the turn and misses by ~300 m; the CA Kalman filter
    // tracks the turn, so the closest approach is small.
    //
    // This test isolates *seeker quality* from the missile's turn authority. It uses an
    // agile (high ClMax*S/m) missile whose available aero g exceeds its 45 g design cap at
    // this altitude (T2.1), so its turn authority is design-limited - the same ~0.5 rad/s
    // the pre-T2.1 constant-45 g missile had. A built-in IR would be aero-limited here and
    // could not out-turn a fast evader, which is a (correct) T2.1 result but would
    // confound the seeker assertion this test exists to make.

    [Fact]
    public void An_Agile_Missile_Closes_On_A_Turning_Target()
    {
        var sim = NewSim();
        // An agile short-range missile: its high ClMax*S/m keeps the available aero g (T2.1)
        // above the 45 g design cap, so it turns at the (design) limit - enough authority to
        // track the evading turn and let the seeker, not the airframe, decide the hit.
        var agile = new MissileType
        {
            Name = "Agile IR", FoxNumber = 1, IsRadarGuided = false,
            Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.75, Proximity = 18,
            SeekerRange = 4_000, SeekerError = 15,
            LaunchMass = 80, PropellantMass = 50, BoostThrust = 50_000, BoostTime = 2.0,
            SustainThrust = 12_000, SustainTime = 6.0,
            ReferenceArea = 0.05, Cd0 = 0.15, ClMax = 6.0,
        };

        // Low altitude (dense air): for a given load factor the induced drag scales as
        // 1/(q*S), so in dense air the agile missile bleeds less speed while pulling its
        // 45 g design limit - it sustains the turn long enough to close in. (Also more
        // realistic: IR missiles are short-range weapons that engage low.)
        var center = new Vec3(20_000, 20_000, 1_000);
        // A sustained evading turn (~2 g): a clear turn a constant-velocity seeker lags and
        // misses on, but gentle enough that the agile missile tracks it without bleeding so
        // much speed (to high-g induced drag) that it decays out of the turn before the fuse.
        const double R = 2_000, V = 200, omega = V / R;
        const double gap = 2_000;

        // Target flying a circle (continuously turning).
        var target = NewAircraft(sim, Faction.Red, center + new Vec3(R, 0, 0));
        target.Bank = 1.0; // hard turn -> counts as evading
        sim.Aircraft.Add(target);

        // Launcher `gap` west of the target, facing east toward it.
        var launcher = NewAircraft(sim, Faction.Blue, center + new Vec3(R - gap, 0, 0), new Loadout().WithMissile(agile, 4));
        launcher.Heading = Math.PI / 2; // east
        sim.Aircraft.Add(launcher);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), agile));
        var m = Assert.Single(sim.Missiles);

        // Fly the target in a circle, step the missile, and track the closest approach.
        var t = 0.0;
        var minDist = double.MaxValue;
        for (var i = 0; i < 300 && m.State != MissileState.Dead; i++)
        {
            t += 0.1;
            var prev = target.Pos;
            target.Pos = center + new Vec3(R * Math.Cos(omega * t), R * Math.Sin(omega * t), 0);
            target.PrevPos = prev;
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }

        // T4.1a: the missile inherits the launcher's airspeed (300 m/s) and boosts to its
        // design max, so it starts slower than the pre-T4.1a model (which launched at design
        // + launcher airspeed). It still closes on the turning target via the Kalman seeker -
        // well inside the ~300 m a constant-velocity seeker would miss by - but the slower
        // start widens the closest approach, so the threshold is relaxed to match.
        Assert.True(minDist < 200,
            $"The agile missile should close on the turning target (closest approach {minDist:F0} m)");
    }

    // --- T1.2: guidance authority is a load-factor limit, not an angular rate ----
    // A missile's turn rate follows from its g limit and its speed (ω = n*g/V), so a
    // low-g missile cannot follow a hard-turning target through the endgame while a
    // high-g one can. This is the kinematic-evasion mechanism the old rad/s field
    // (~1 900 g) had erased.

    private static MissileType Interceptor(double maxTurnG) => new()
    {
        Name = $"BVR-{maxTurnG}G", FoxNumber = 3, IsRadarGuided = true,
        Speed = 850, MaxRange = 60_000, LaunchRange = 60_000, LockRange = 60_000,
        MaxAspect = 1.6, MaxTurnG = maxTurnG, Pk = 0.55, Proximity = 25,
        SeekerRange = 20_000, SeekerError = 1, // a clean seeker: isolate the turn limit
    };

    /// <summary>
    /// Fly one beam-crossing shot at a 7 g circling target and return the closest approach
    /// (m). The target is driven along its circle by hand (as in the P3 test), so the only
    /// variable between the two runs is the missile's load-factor limit.
    /// </summary>
    private static double ClosestApproachAgainstAHardTurn(double maxTurnG)
    {
        var sim = NewSim();
        var center = new Vec3(20_000, 20_000, 8_000);
        const double V = 300, R = 1_300; // ~7 g sustained turn
        var omega = V / R;

        var type = Interceptor(maxTurnG);
        var target = NewAircraft(sim, Faction.Red, center + new Vec3(R, 0, 0));
        target.Bank = 1.0;
        sim.Aircraft.Add(target);

        // Launcher 5 km west of the target, heading east: the target crosses the nose at 90°.
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(16_000, 20_000, 8_000),
            new Loadout().WithMissile(type, 4));
        launcher.Heading = Math.PI / 2; // east
        sim.Aircraft.Add(launcher);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), type));
        var m = Assert.Single(sim.Missiles);

        var t = 0.0;
        var minDist = double.MaxValue;
        for (var i = 0; i < 200 && m.State != MissileState.Dead; i++)
        {
            t += 0.1;
            var prev = target.Pos;
            target.Pos = center + new Vec3(R * Math.Cos(omega * t), R * Math.Sin(omega * t), 0);
            target.PrevPos = prev;
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }
        return minDist;
    }

    [Fact]
    public void A_Hard_Turning_Target_Defeats_A_Low_G_Missile_But_Not_A_High_G_One()
    {
        var lowG = ClosestApproachAgainstAHardTurn(15);
        var highG = ClosestApproachAgainstAHardTurn(50);

        Assert.True(lowG > highG,
            $"The low-g missile should miss by more than the high-g one (low {lowG:F0} m vs high {highG:F0} m)");
        Assert.True(highG < 60,
            $"A 50 g missile should track a 7 g target closely (high {highG:F0} m, low {lowG:F0} m)");
        // T4.1a: a legacy constant-speed missile flies at its design max (850 m/s), not the
        // old design + launcher airspeed (1150). The higher speed raises the 15 g missile's
        // turn rate (ω = n*g/V), so the clean Kalman seeker compensates for more of the
        // target's turn and the low-g missile closes in tighter than the pre-T4.1a baseline.
        // The point this test makes is the relative comparison (the low-g missile still
        // misses more than the high-g one), so the absolute floor is relaxed to match.
        Assert.True(lowG > 20,
            $"A 15 g missile should be out-turned by a 7 g target (low {lowG:F0} m, high {highG:F0} m)");
    }

    // --- R6: the missile bleeds energy in a hard turn ----------------------------
    // A missile sustaining a hard turn loses energy to induced drag: it decays faster than
    // one flying straight. T2.1: this now tests the real energy model (the induced drag
    // from the turn, integrated by MissileKinematics.StepSpeed) rather than the old R6
    // linear proxy. The missile is stepped past burnout first (so it is decaying under
    // drag, not accelerating under thrust), and the target is kept out of the seeker's
    // range while it coasts straight.

    [Fact]
    public void A_Missile_Bleeds_Energy_In_A_Hard_Turn_And_Recovers_When_Straight()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000)); // 2.5 km north, inside the IR's aspect-scaled seeker lock (T4.3(b))
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        var m = Assert.Single(sim.Missiles);

        // Move the target far out *and off to the side* (beyond the 4 km seeker range)
        // so the missile coasts straight with no guidance, and step past burnout (8 s >
        // 6 s total burn) so it is decaying under drag rather than accelerating under
        // thrust. The off-axis placement matters (T4.3(a)): the coasting missile closes
        // north, and the target re-enters the seeker ring near the end of the coast at a
        // ~50° bearing - so the missile must turn hard to chase it, with no teleport and
        // no transient. (A dead-north far target would re-acquire on a collision course -
        // no turn, no bleed - and a teleported target kicks the seeker's velocity estimate
        // into making the aspect look non-closing: PN's command scales with the closing
        // speed, and V_c <= 0 gets no command at all - the honest PN beam weakness
        // T4.3(d) exploits.)
        target.Pos = new Vec3(23_000, 29_000, 8_000); // ~9.5 km out, north-east: beyond the seeker range
        for (var i = 0; i < 80; i++) sim.Weapons.StepMissiles(0.1);
        var straightSpeed = m.Speed; // decaying under drag (flying straight)

        // The missile re-acquired the off-axis target during the coast; one more second
        // of chase is a turn at (near) the available aero g.
        for (var i = 0; i < 10; i++) sim.Weapons.StepMissiles(0.1); // 1 s of hard turn
        var turnSpeed = m.Speed; // < straightSpeed (the induced drag from the turn bled energy)

        // The missile is demand-limited at its available aero g (the thin air at 8000 m
        // supports only a few g at this coasting speed), so the "hard" turn is a turn at
        // that limit - well above the ~1 g of straight flight, which is what makes the
        // induced-drag comparison below meaningful.
        Assert.True(m.LoadFactor > 2,
            $"Expected a turn at the available aero g during the turn, got {m.LoadFactor:F1} g");
        Assert.True(turnSpeed < straightSpeed,
            $"Expected the missile to bleed energy in a hard turn (straight {straightSpeed:F0} m/s -> turn {turnSpeed:F0} m/s)");

        // Put the target 2 km dead ahead along the missile's current heading and drop the
        // seeker's (now stale) track: a real seeker re-acquiring a target straight ahead
        // does not demand a turn. The missile should decay more slowly (less induced drag).
        target.Pos = m.Pos + m.Vel.Normalized * 2_000;
        m.SeekerTrack = null;
        for (var i = 0; i < 10; i++) sim.Weapons.StepMissiles(0.1); // 1 s of straight flight
        var recoveredSpeed = m.Speed;

        // The missile is decaying (past burnout), so its speed falls over time. The correct
        // comparison is the decay *rate*: a hard turn (high induced drag) bleeds energy
        // faster than straight flight (low induced drag).
        var turnDecay = straightSpeed - turnSpeed;       // speed lost during the 1 s turn
        var recoveryDecay = turnSpeed - recoveredSpeed;  // speed lost during the 1 s recovery
        Assert.True(turnDecay > recoveryDecay,
            $"Expected the missile to decay faster in a hard turn (turn {turnDecay:F0} m/s vs recovery {recoveryDecay:F0} m/s)");
    }

    // --- R9: the lock-loss diagnostic record -------------------------------------
    // When a radar-guided missile's midcourse datalink picture is lost (it goes pitbull),
    // the weapons system records a diagnostic LockLoss capturing the cause factors (range,
    // stealth, jamming, who else held the target, how stale the last estimate was). This
    // test pins that the record is populated with the correct values (R9: it was never
    // asserted anywhere).

    [Fact]
    public void A_Radar_Missile_Records_A_LockLoss_When_The_Datalink_Picture_Is_Lost()
    {
        var sim = NewBigSim();
        var bvr = BvrMissile(); // one instance, reused so the loadout and the launch agree
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000), new Loadout().WithMissile(bvr, 4));
        // 50 km north: within the 90 km launch range but beyond the 40 km seeker range,
        // so the missile is on midcourse guidance (not the seeker) from the start.
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 60_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // The launcher's radar holds a contact on the target (so midcourse engages).
        launcher.Contacts.Add(ContactOn(target, launcher.Pos));

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), bvr));
        var m = Assert.Single(sim.Missiles);

        // Step the missile past the 1.2 s coast: it is in the midcourse phase (the target
        // is beyond the 40 km seeker range), so it receives midcourse updates and has an
        // estimate. No lock loss yet (the datalink is live).
        for (var i = 0; i < 20; i++) sim.Weapons.StepMissiles(0.1); // 2 s > 1.2 s coast
        Assert.True(m.HasEstimate, "The missile should have received at least one midcourse update");
        Assert.Empty(sim.LockLosses);

        // Remove the contact from the launcher's contacts: the datalink picture is lost.
        launcher.Contacts.Clear();

        // Step the missile one more tick: the datalink picture is lost, so it goes pitbull
        // and records a LockLoss (once, when the link first drops).
        sim.Weapons.StepMissiles(0.1);

        var loss = Assert.Single(sim.LockLosses);
        Assert.Equal(m.Id, loss.MissileId);
        Assert.Equal(launcher.Id, loss.LauncherId);
        Assert.Equal(target.Id, loss.TargetId);
        Assert.Equal(launcher.Callsign, loss.LauncherName);
        Assert.Equal(target.Callsign, loss.TargetName);
        Assert.True(loss.LauncherAlive,
            "The launcher is still alive (the lock was lost because the picture was removed, not because the launcher died)");
        Assert.False(loss.Jammed, "The target is not jamming");
        Assert.True(loss.AlliedHolding == 0,
            $"No allied sensor should hold the target (the launcher's contact was removed and there are no other allies), got {loss.AlliedHolding}");
    }

    // --- Midcourse: the no-escape zone -------------------------------------------
    // A radar-guided missile steered by midcourse guidance can only close on a target
    // that is fleeing slower than it. Beyond the no-escape zone (MaxRange*(1-Vt/Speed))
    // it expires before reaching the target. This test pins the energy limit: a missile
    // launched at a fleeing target beyond the no-escape zone expires; one launched inside
    // it closes to the seeker range.

    private static MissileType BvrMissile() => new()
    {
        Name = "BVR", FoxNumber = 3, IsRadarGuided = true,
        Speed = 1_372, MaxRange = 90_000, LaunchRange = 90_000, LockRange = 90_000,
        MaxAspect = 1.5, MaxTurnG = 30, Pk = 0.55, Proximity = 25,
        SeekerRange = 40_000, SeekerError = 8,
    };

    /// <summary>A sim with a large (200 km) area so a long-range engagement stays in-bounds.</summary>
    private static BattleSimulation NewBigSim() => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Big", Era = Era.Modern, Width = 200_000, Depth = 200_000,
            BlueBase = new Vec3(10_000, 10_000, 0), RedBase = new Vec3(190_000, 190_000, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    [Fact]
    public void Bvr_Missile_Expires_Beyond_The_NoEscape_Zone()
    {
        var sim = NewBigSim();
        var type = BvrMissile();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north
        // Target 80 km north, fleeing north at 300 m/s (NewAircraft sets Speed 300, Heading
        // 0 = north) - beyond the ~70 km no-escape zone.
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 180_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // The launcher's radar holds a contact (so midcourse engages).
        launcher.Contacts.Add(new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 80_000, Quality = 1.0, Source = SensorType.Radar,
        });

        // Launch the missile *directly* (bypassing the launch gate, which now refuses a
        // target beyond the no-escape zone): this test verifies the *physics* (the missile
        // expires before closing on a fleeing target), not the gate (see
        // Bvr_Launch_Rejected_Beyond_The_NoEscape_Zone for the gate).
        var fwd = Vec3.FromHeading(launcher.Heading);
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = launcher.Pos,
            Vel = fwd * (type.Speed + launcher.Speed) + new Vec3(0, 0, launcher.ClimbRate),
        };
        sim.Missiles.Add(m);

        var minDist = double.MaxValue;
        for (var i = 0; i < 1_000 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1; // the target keeps fleeing
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }

        // The missile expires (it can't catch a target fleeing beyond the no-escape zone).
        // It gets within seeker range (the seeker activates) but runs out of energy before
        // closing to the proximity fuse - so it never hits.
        Assert.Equal(MissileState.Dead, m.State);
        Assert.True(minDist < type.SeekerRange,
            $"Expected the missile to reach seeker range (closest {minDist:F0} m)");
        Assert.True(minDist > type.Proximity,
            $"Expected the missile to expire beyond the fuse (closest {minDist:F0} m)");
    }

    [Fact]
    public void Bvr_Launch_Rejected_Beyond_The_NoEscape_Zone()
    {
        var sim = NewBigSim();
        var type = BvrMissile();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north
        // Target 80 km north, fleeing north at 300 m/s - beyond the ~70 km no-escape zone.
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 180_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        launcher.Contacts.Add(new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 80_000, Quality = 1.0, Source = SensorType.Radar,
        });

        // T2.1(b): the target is beyond the no-escape zone, so the launch gate refuses to
        // fire (a missile launched here would run out of energy before closing on the
        // fleeing target). The gate uses the energy-model no-escape range, capped by the
        // design launch range.
        Assert.False(sim.Weapons.TryLaunchMissile(launcher, launcher.Contacts[0], type));
        Assert.Empty(sim.Missiles);
    }

    // --- Loft: a long shot climbs through the burn, then dives (T2.1c) -----------------
    // A lofted missile trades speed for altitude through the boost + sustain burn, reaching
    // a high apex where the air is thinner (less drag), then dives down on the target once
    // the motor burns out. The thin-air coast is what lets a lofted long shot out-range a
    // direct (level) one.

    /// <summary>A long-range missile with the energy model; <paramref name="loftAngle"/> selects loft vs direct.</summary>
    private static MissileType LoftMissile(double loftAngle) => new()
    {
        Name = "LOFT", FoxNumber = 3, IsRadarGuided = true,
        Speed = 1_500, MaxRange = 200_000, LaunchRange = 200_000, LockRange = 200_000,
        MaxAspect = 1.5, MaxTurnG = 35, Pk = 0.55, Proximity = 25,
        SeekerRange = 40_000, SeekerError = 8,
        // Energy model (like the ARH built-in):
        LaunchMass = 160, PropellantMass = 100, BoostThrust = 100_000, BoostTime = 2.0,
        SustainThrust = 25_000, SustainTime = 6.0, ReferenceArea = 0.03, Cd0 = 0.2, ClMax = 3.0,
        LoftAngle = loftAngle,
    };

    [Fact]
    public void Lofted_Long_Shot_Out_Ranges_A_Direct_One()
    {
        var sim = NewBigSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 20_000, 8_000), new Loadout());
        launcher.Heading = 0; // north
        // A stationary target far north: the missile flies toward it and expires short, so
        // the target only sets the flight direction (a pure range comparison).
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 190_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);
        launcher.Contacts.Add(new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = Vec3.Zero, // stationary: a pure range test
            Range = 170_000, Quality = 1.0, Source = SensorType.Radar,
        });

        double MaxNorthDistance(bool lofting)
        {
            var type = LoftMissile(lofting ? 0.6 : 0.0);
            var fwd = Vec3.FromHeading(launcher.Heading);
            var m = new Missile(sim.NextId())
            {
                Type = type,
                LauncherId = launcher.Id,
                Faction = launcher.Faction,
                TargetId = target.Id,
                OriginalTargetId = target.Id,
                Pos = launcher.Pos,
                Vel = fwd * (type.Speed + launcher.Speed) + new Vec3(0, 0, launcher.ClimbRate),
                Lofting = lofting,
            };
            sim.Missiles.Add(m);
            var maxNorth = 0.0;
            for (var i = 0; i < 3_000 && m.State != MissileState.Dead; i++)
            {
                sim.Weapons.StepMissiles(0.1);
                maxNorth = Math.Max(maxNorth, m.Pos.Y - launcher.Pos.Y);
            }
            sim.Missiles.Clear();
            return maxNorth;
        }

        var direct = MaxNorthDistance(lofting: false);
        var lofted = MaxNorthDistance(lofting: true);
        Assert.True(lofted > direct,
            $"Expected the lofted shot to out-range the direct one (lofted {lofted:F0} m vs direct {direct:F0} m)");
    }

    // --- Pitbull: the missile flies to the last intercept solution after the datalink drops ---
    // When a radar-guided missile's midcourse lock is lost (the contact drops), it goes
    // pitbull: it flies to a *fixed* intercept point (the last guidance estimate
    // extrapolated to the intercept, computed once) until its own seeker activates within
    // SeekerRange. The outcome depends on the quality of the last estimate: a *fresh*
    // estimate (the target on a steady trajectory) lets the missile close on the target;
    // a *stale* estimate (the target has maneuvered since the estimate was made) makes the
    // missile diverge. The point is fixed (not re-aimed every tick), so a shot already on
    // a clean closing path stays on it - no over-correction.

    [Fact]
    public void Radar_Missile_Pitbulls_When_Midcourse_Is_Lost()
    {
        var sim = NewBigSim();
        var type = BvrMissile();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north
        // The target: 60 km north, fleeing north at 300 m/s (steady, no maneuver).
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 160_000, 8_000));
        target.Heading = 0; target.Speed = 300; // fleeing north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // The launcher's contact is *fresh* (accurate): it tracks the target's true position
        // and velocity. The fire gate passes (60 km < 90 km launch range, 0° aspect), so the
        // missile launches on the target.
        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 60_000, Quality = 1.0, Source = SensorType.Radar,
        };
        launcher.Contacts.Add(contact);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, type));
        var m = Assert.Single(sim.Missiles);

        // Coast out, then midcourse guidance for a while (the contact is fresh, so the
        // missile's last estimate is accurate). The target keeps fleeing north (steady), so
        // the estimate stays valid. Then the contact drops (the datalink picture is lost) -
        // the missile goes pitbull to the fixed intercept point.
        for (var i = 0; i < 30; i++)
        {
            target.Pos += target.Velocity * 0.1; // the target keeps fleeing north
            contact.EstimatedPosition = target.Pos; // the radar tracks the target (fresh)
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
        }
        launcher.Contacts.Clear(); // the datalink picture is lost

        var minDist = double.MaxValue;
        for (var i = 0; i < 700 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1; // the target keeps fleeing north
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }

        // The pitbull flew to the (fresh) intercept point and the missile closed on the
        // target: it got within the seeker range (so the seeker activates).
        Assert.True(minDist < type.SeekerRange,
            $"Expected the missile to pitbull and close on the target (closest {minDist:F0} m, seeker range {type.SeekerRange:F0} m)");
    }

    [Fact]
    public void Radar_Missile_Diverges_When_The_Estimate_Is_Stale()
    {
        // The control: the missile is launched on a *stale* contact estimate (60 km east of
        // the target's true position), so it aims off the target. The target then turns west
        // and the contact drops - the missile's last estimate is stale, so the pitbull flies
        // to a diverging intercept point and the missile never comes within the seeker range.
        var sim = NewBigSim();
        var type = BvrMissile();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = Math.PI / 2; // east
        // The target's *true* position: 60 km north of the launcher.
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 160_000, 8_000));
        target.Speed = 0; // stationary at first
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // The launcher's contact is a *stale* estimate: 60 km north but 60 km east of the
        // target's true position (the target moved since the estimate was made). The fire
        // gate passes (84.9 km < 90 km launch range, 45° aspect < 1.5 rad), so the missile
        // launches - but it is aimed off the target.
        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = new Vec3(160_000, 160_000, 8_000), // 60 km east of the target
            EstimatedVelocity = Vec3.Zero,
            Range = 84_900, Quality = 1.0, Source = SensorType.Radar,
        };
        launcher.Contacts.Add(contact);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, type));
        var m = Assert.Single(sim.Missiles);

        // Coast out, then midcourse guidance for a while (the contact is stale, so the
        // missile aims off the target). Then the target turns west and the contact drops
        // (the datalink picture is lost) - the missile goes pitbull on the stale estimate.
        for (var i = 0; i < 30; i++) sim.Weapons.StepMissiles(0.1);
        target.Heading = 3 * Math.PI / 2; target.Speed = 300; // the target turns west
        launcher.Contacts.Clear(); // the datalink picture is lost

        var minDist = double.MaxValue;
        for (var i = 0; i < 700 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1; // the target keeps flying west
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }

        // The pitbull flew to the (stale) intercept point and the missile diverged: it
        // never came within the seeker range.
        Assert.True(minDist > type.SeekerRange,
            $"Expected the missile to diverge on the stale estimate (closest {minDist:F0} m, seeker range {type.SeekerRange:F0} m)");
    }

    // --- Active vs semi-active (T3.4): the illumination dependency ----------------
    // A semi-active (SARH) seeker is a passive receiver: it can only track while the
    // launcher's radar keeps illuminating the target. An active (ARH) seeker homes
    // autonomously, fire-and-forget. So the instant the launcher loses the target (it
    // jacks out of the radar, is jammed past burn-through, or turns away), a semi-active
    // shot goes blind and pitbulls to its stale intercept point, while an active shot keeps
    // homing on the target. This is the core of why the F-16's fire-and-forget AIM-120
    // outperforms the MiG-29's R-27 against a maneuvering, jamming defender.

    /// <summary>
    /// Launch a BVR missile at a target 50 km out (outside the 40 km seeker range), hold
    /// the launcher's radar picture while it closes on midcourse, then drop the contact and
    /// hard-turn the target 90°. Returns the missile's closest approach (m). Identical for
    /// both guidance modes except the Fox number (2 = SARH, 3 = ARH).
    /// </summary>
    private static double ClosestApproachAfterIlluminationLoss(bool semiActive)
    {
        var sim = NewBigSim();
        var type = new MissileType
        {
            Name = semiActive ? "SARH" : "ARH",
            FoxNumber = semiActive ? 2 : 3,
            IsRadarGuided = true,
            Speed = 1_372, MaxRange = 90_000, LaunchRange = 90_000, LockRange = 90_000,
            MaxAspect = 1.5, MaxTurnG = 40, Pk = 0.55, Proximity = 25,
            SeekerRange = 40_000, SeekerError = 8,
        };
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north
        // The target: 50 km north - outside the 40 km seeker range, so the shot opens on
        // midcourse guidance (a fresh contact estimate every tick while the picture holds).
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 150_000, 8_000));
        target.Heading = 0; target.Speed = 300; // fleeing north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // The launcher keeps a fresh radar contact on the target (it is illuminating it).
        // The T4.1(b) illumination model reads the launcher's *own* sensor picture
        // (OwnContacts) for a semi-active shot, so both the own-radar list and the
        // data-linked list must hold the contact while the illumination holds.
        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 50_000, Quality = 1.0, Source = SensorType.Radar,
        };
        launcher.Contacts.Add(contact);
        launcher.OwnContacts.Add(contact);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, type));
        var m = Assert.Single(sim.Missiles);

        // Phase 1: the picture holds - midcourse guidance on a fresh estimate. The missile
        // closes from 50 km to inside the seeker range (~14 s at the closing rate).
        for (var i = 0; i < 140 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            contact.EstimatedPosition = target.Pos;
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
        }

        // Phase 2: the launcher loses the picture (the target jacks out of the radar / is
        // jammed past burn-through) and hard-turns east.
        launcher.Contacts.Clear();
        launcher.OwnContacts.Clear();
        target.Heading = Math.PI / 2; target.Speed = 300;

        var minDist = double.MaxValue;
        for (var i = 0; i < 400 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }
        return minDist;
    }

    [Fact]
    public void A_Blinded_SemiActive_Shot_Diverges_While_An_Active_Shot_Keeps_Homing()
    {
        var semiActiveMiss = ClosestApproachAfterIlluminationLoss(semiActive: true);
        var activeMiss = ClosestApproachAfterIlluminationLoss(semiActive: false);

        // The fire-and-forget active shot keeps homing on the target's true position, so it
        // closes in tightly even after the launcher loses the picture. The semi-active shot,
        // blinded the moment the illumination drops, pitbulls to the stale (pre-turn)
        // intercept point and diverges from the hard-turning target.
        Assert.True(activeMiss < 2_000,
            $"expected the active (fire-and-forget) shot to keep homing (closest {activeMiss:F0} m)");
        Assert.True(semiActiveMiss > 5_000,
            $"expected the blinded semi-active shot to diverge (closest {semiActiveMiss:F0} m)");
        Assert.True(semiActiveMiss > activeMiss,
            $"the blinded semi-active shot must miss worse than the fire-and-forget one (SARH {semiActiveMiss:F0} m vs ARH {activeMiss:F0} m)");
    }

    [Fact]
    public void A_SemiActive_Shot_Is_Blinded_When_The_Launcher_Turns_Cold_But_An_Active_Shot_Is_Not()
    {
        var semiActiveMiss = OffBoresightMiss(semiActive: true);
        var activeMiss = OffBoresightMiss(semiActive: false);

        // The launcher keeps its radar on and its own track (OwnContacts) but turns 180°
        // cold, putting the target outside the +/-60° illumination gimbal. A semi-active
        // missile is guided by the *reflection* of that radar, so it goes blind and flies
        // to its stale intercept point; an active (fire-and-forget) missile keeps the
        // data-linked midcourse picture and still homing. This is the physical cost of
        // SARH that restores the AMRAAM's advantage (T4.1b).
        Assert.True(semiActiveMiss > 5_000,
            $"expected the cold launcher's semi-active shot to diverge (closest {semiActiveMiss:F0} m)");
        Assert.True(activeMiss < 2_000,
            $"expected the fire-and-forget active shot to keep homing through the turn (closest {activeMiss:F0} m)");
    }

    [Fact]
    public void A_SemiActive_Shot_Is_Not_Guided_By_A_Passive_Track_But_An_Active_Shot_Is()
    {
        var semiActiveMiss = PassiveOnlyTrackMiss(semiActive: true);
        var activeMiss = PassiveOnlyTrackMiss(semiActive: false);

        // The launcher's radar is on and the data-linked picture (Contacts) still holds the
        // target, but its *own* radar picture has only a passive (IRST) track - it is not
        // illuminating the target. A semi-active missile homes on the reflection of the
        // radar, so it goes blind; a fire-and-forget active missile keeps the data-linked
        // midcourse picture and still homes.
        Assert.True(semiActiveMiss > 5_000,
            $"expected a passive-track-only launcher's semi-active shot to go blind (closest {semiActiveMiss:F0} m)");
        Assert.True(activeMiss < 2_000,
            $"expected the active shot to keep homing on the data-linked picture (closest {activeMiss:F0} m)");
    }

    // --- W2.1b: the fire-and-forget launch-quality exemption -------------------------
    // The jamming quality cliff (T3.2(a)) collapses a radar track's quality inside the
    // jammer's envelope, below the skill-scaled launch bar - so a BVR engagement against
    // a jamming defender degenerates to visual-range shots. An ARH missile homes on its
    // *own* seeker after launch: the launcher's track only cues it and feeds midcourse
    // updates, so a jamming-degraded but fresh (non-coasted) radar fix is enough to
    // launch one. A SARH keeps the full bar - its terminal homing rides the launcher's
    // illumination, and a poor track predicts a poor shot.

    [Fact]
    public void Only_Active_Radar_Missiles_Are_Fire_And_Forget()
    {
        // The exemption is driven by the type's own Fox convention (the catalog's data):
        // Fox 3 (ARH) is fire-and-forget; SARH (Fox 2), IR (Fox 1), and the
        // command-guided SAM (Fox 0) are not.
        var catalog = TestData.MissileCatalog();
        foreach (var name in new[] { "AIM-120D", "Meteor", "R-77", "PL-15", "AGM-88C", "AGM-88E", "Kh-31P" })
            Assert.True(catalog.Find(name)!.IsFireAndForget, $"{name}: an active-radar missile is fire-and-forget");
        foreach (var name in new[] { "AIM-7", "R-27" })
            Assert.False(catalog.Find(name)!.IsFireAndForget, $"{name}: a semi-active missile needs the launcher's radar");
        foreach (var name in new[] { "AIM-9X", "R-73", "SAM" })
            Assert.False(catalog.Find(name)!.IsFireAndForget, $"{name}: not an active-radar missile");
    }

    [Fact]
    public void The_Gate_Launches_An_Arh_On_A_Fresh_Jammed_Track_But_Holds_A_Sarh()
    {
        // The gate half of the exemption (the pilot's InEnvelope mirrors the same
        // predicate and flag - decision/gate agreement, the T4.3(c) rule): the same
        // jamming-degraded but fresh radar fix (quality 0.40, below the 0.45 bar for a
        // default-skill launcher) launches the ARH and holds the SARH. Geometry is the
        // illumination test's proven-flying 50 km shot - only the Fox number and the
        // track quality differ.
        var sim = NewBigSim();
        static MissileType Bvr(string name, int fox) => new()
        {
            Name = name, FoxNumber = fox, IsRadarGuided = true,
            Speed = 1_372, MaxRange = 90_000, LaunchRange = 90_000, LockRange = 90_000,
            MaxAspect = 1.5, MaxTurnG = 40, Pk = 0.55, Proximity = 25,
            SeekerRange = 40_000, SeekerError = 8,
        };
        var arh = Bvr("ARH", 3);
        var sarh = Bvr("SARH", 2);
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000),
            new Loadout().WithMissile(arh, 4).WithMissile(sarh, 4));
        launcher.Heading = 0; // north
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 150_000, 8_000));
        target.Heading = 0; target.Speed = 300; // fleeing north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // A jamming-degraded but fresh (non-coasted) radar fix: quality 0.40 < 0.45.
        var jammed = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 50_000, Quality = 0.40, Source = SensorType.Radar,
        };

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, jammed, sarh),
            "a SARH must hold on a track below the quality bar — its terminal homing needs the launcher's illumination");
        Assert.True(sim.Weapons.TryLaunchMissile(launcher, jammed, arh),
            "an ARH launches on a fresh (non-coasted) radar fix even below the bar — its own seeker does the acquisition");
        Assert.Single(sim.Missiles);
    }

    /// <summary>
    /// Launch a BVR missile at a target 50 km out (beyond its 40 km seeker range), guide
    /// it for 5 s on a radar illumination picture, then drop the launcher's *own* radar
    /// track while keeping the data-linked picture (Contacts) and substituting a passive
    /// (IRST) own-track. The target hard-turns east so a pitbull shot misses. Returns the
    /// missile's closest approach (m). The only difference between the two modes is the
    /// Fox number: 2 (SARH) needs its own radar return, 3 (ARH) uses the data link.
    /// </summary>
    private static double PassiveOnlyTrackMiss(bool semiActive)
    {
        var sim = NewBigSim();
        var type = new MissileType
        {
            Name = semiActive ? "SARH" : "ARH",
            FoxNumber = semiActive ? 2 : 3,
            IsRadarGuided = true,
            Speed = 1_372, MaxRange = 90_000, LaunchRange = 90_000, LockRange = 90_000,
            MaxAspect = 1.5, MaxTurnG = 40, Pk = 0.55, Proximity = 25,
            SeekerRange = 40_000, SeekerError = 8,
        };
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north, pointed at the target
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 150_000, 8_000));
        target.Heading = 0; target.Speed = 300; // fleeing north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 50_000, Quality = 1.0, Source = SensorType.Radar,
        };
        launcher.Contacts.Add(contact);
        launcher.OwnContacts.Add(contact);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, type));
        var m = Assert.Single(sim.Missiles);

        // Phase 1: the radar is on-point, so the shot is guided while it closes.
        for (var i = 0; i < 50 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            contact.EstimatedPosition = target.Pos;
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
        }

        // Phase 2: the launcher's own radar track drops (jammed/notched) but its IRST still
        // sees the target. The data-linked picture (Contacts) holds. The target hard-turns
        // east so a pitbull shot to the stale intercept point misses.
        launcher.OwnContacts.Clear();
        launcher.OwnContacts.Add(new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 50_000, Quality = 1.0, Source = SensorType.InfraredSearch,
        });
        target.Heading = Math.PI / 2; target.Speed = 300;

        var minDist = double.MaxValue;
        for (var i = 0; i < 400 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            contact.EstimatedPosition = target.Pos;
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }
        return minDist;
    }

    /// <summary>
    /// Launch a BVR missile at a target 50 km out (beyond its 40 km seeker range), guide
    /// it for 5 s on a live illumination picture, then turn the launcher 180° cold while
    /// keeping the radar on and both contact lists populated. The target hard-turns east
    /// so a pitbull shot misses. Returns the missile's closest approach (m). The only
    /// difference between the two modes is the Fox number: 2 (SARH) pays the gimbal,
    /// 3 (ARH) does not.
    /// </summary>
    private static double OffBoresightMiss(bool semiActive)
    {
        var sim = NewBigSim();
        var type = new MissileType
        {
            Name = semiActive ? "SARH" : "ARH",
            FoxNumber = semiActive ? 2 : 3,
            IsRadarGuided = true,
            Speed = 1_372, MaxRange = 90_000, LaunchRange = 90_000, LockRange = 90_000,
            MaxAspect = 1.5, MaxTurnG = 40, Pk = 0.55, Proximity = 25,
            SeekerRange = 40_000, SeekerError = 8,
        };
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 100_000, 8_000), new Loadout().WithMissile(type, 4));
        launcher.Heading = 0; // north, pointed at the target
        var target = NewAircraft(sim, Faction.Red, new Vec3(100_000, 150_000, 8_000));
        target.Heading = 0; target.Speed = 300; // fleeing north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = 50_000, Quality = 1.0, Source = SensorType.Radar,
        };
        launcher.Contacts.Add(contact);
        launcher.OwnContacts.Add(contact);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, type));
        var m = Assert.Single(sim.Missiles);

        // Phase 1: the radar is on-point, so the shot is guided while it closes.
        for (var i = 0; i < 50 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            contact.EstimatedPosition = target.Pos;
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
        }

        // Phase 2: turn cold. The radar still holds the track (OwnContacts) and the
        // data-linked picture (Contacts) - only the antenna pointing has changed - so a
        // divergence can only come from the illumination gimbal. The target hard-turns
        // east so a pitbull shot to the stale intercept point misses.
        launcher.Heading = Math.PI;
        target.Heading = Math.PI / 2; target.Speed = 300;

        var minDist = double.MaxValue;
        for (var i = 0; i < 400 && m.State != MissileState.Dead; i++)
        {
            target.Pos += target.Velocity * 0.1;
            contact.EstimatedPosition = target.Pos;
            contact.EstimatedVelocity = target.Velocity;
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - target.Pos).Length);
        }
        return minDist;
    }


    // --- Decoy -> re-acquire (R7) ---------------------------------------------------

    [Fact]
    public void Decoyed_Arh_Reacquires_Its_Target_After_The_Delay()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        a.PrevPos = a.Pos;
        sim.Aircraft.Add(a);

        // A decoyed ARH (ReacquireDelay = 3.0 s): the seeker re-locks the true target once
        // the decoy burns out, provided the target is still alive and within seeker range.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Arh,
            LauncherId = 0,
            Faction = Faction.Blue,
            TargetId = null,
            OriginalTargetId = a.Id,
            Decoyed = true,
            DecoyAge = 10,
            Age = 10,
            State = MissileState.Seek,
            Pos = new Vec3(21_000, 20_000, 8_000),
            // T2.1: a real (non-zero) velocity so the missile is not "out of energy"
            // (the energy model destroys a missile whose speed has fallen below the floor
            // once its propellant is exhausted - this one is past burnout at Age = 10).
            Vel = new Vec3(-200, 0, 0),
        };
        sim.Missiles.Add(m);

        // Step until Age - DecoyAge exceeds the 3.0 s ReacquireDelay. (31 ticks to absorb
        // floating-point accumulation in the Age += dt loop; the condition is >= 3.0.)
        for (var i = 0; i < 31; i++)
            sim.Weapons.StepMissiles(0.1);

        Assert.False(m.Decoyed, "Expected the ARH to re-acquire its target after the decoy burned out");
        Assert.Equal(a.Id, m.TargetId);
        Assert.Null(m.SeekerTrack); // re-acquires from a fresh track (set to null on re-lock)
    }

    [Fact]
    public void Decoyed_Ir_Stays_Decoyed_When_It_Cannot_Reacquire()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        a.PrevPos = a.Pos;
        sim.Aircraft.Add(a);

        // An IR missile (ReacquireDelay = 0): a decoy is permanent - the seeker locks onto
        // the flare and is lost. It coasts straight until its range budget runs out.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 0,
            Faction = Faction.Blue,
            TargetId = null,
            OriginalTargetId = a.Id,
            Decoyed = true,
            DecoyAge = 10,
            Age = 10,
            State = MissileState.Seek,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = Vec3.Zero,
        };
        sim.Missiles.Add(m);

        // Step well past any hypothetical re-acquire window.
        for (var i = 0; i < 100; i++)
            sim.Weapons.StepMissiles(0.1);

        Assert.True(m.Decoyed, "Expected the IR to stay decoyed (ReacquireDelay = 0)");
        Assert.Null(m.TargetId);
    }

    // --- F1: the seeker gimbal (field-of-regard limit) --------------------------------
    // The seeker is fixed on the missile's axis and can only track while the target stays
    // inside its field of regard (the cone around that axis, the type's GimbalLimit). A
    // hard break at close range or an overshoot swings the LOS outside the cone: the
    // seeker loses lock and the missile falls through to the guidance fallbacks - for an
    // IR missile (no midcourse datalink) a straight coast - and re-acquires when the
    // target re-enters the cone (the re-acquire window rides on the existing stale-track
    // machinery). The same cone test gates the gate's two-body prediction
    // (MissileIntercept) - one policy source (the B1 lesson); the gate side is pinned in
    // MissileEnvelopeTests.

    [Fact]
    public void AGimbalLimited_Seeker_Loses_Lock_Outside_The_Cone_And_Reacquires_Inside_It()
    {
        var sim = NewSim();
        // A narrow-gimbal IR missile (~20° field-of-regard half-angle - a gimbal-limited
        // seeker, far tighter than any shipped HOBS type) and its unlimited-gimbal twin,
        // flown together so the cone is the only difference between them.
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_000, 8_000));
        target.PrevPos = target.Pos;
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // Two missiles 100 m apart, both homing on the same target 2 km dead north -
        // inside the 4 km seeker range and (for the narrow one) inside the cone. Added
        // directly in the Seek state to pin the guidance behaviour without the launch gate.
        var mNarrow = new Missile(sim.NextId())
        {
            Type = MissileTestTypes.LegacyType(gimbalLimit: 0.35),
            LauncherId = launcher.Id,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            State = MissileState.Seek,
            Pos = new Vec3(20_000, 20_000, 8_000),
            Vel = new Vec3(0, 850, 0),
        };
        var mUnlimited = new Missile(sim.NextId())
        {
            Type = MissileTestTypes.LegacyType(),
            LauncherId = launcher.Id,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            State = MissileState.Seek,
            Pos = new Vec3(20_100, 20_000, 8_000),
            Vel = new Vec3(0, 850, 0),
        };
        sim.Missiles.Add(mNarrow); sim.Missiles.Add(mUnlimited);

        // Phase A - acquisition: the target is dead ahead, inside both cones. Both
        // seekers hold a fresh track (the track's last fix is the missile's own age).
        sim.Weapons.StepMissiles(0.1);
        sim.Weapons.StepMissiles(0.1);
        Assert.NotNull(mNarrow.SeekerTrack);
        Assert.NotNull(mUnlimited.SeekerTrack);
        Assert.Equal(mNarrow.Age, mNarrow.SeekerTrack!.LastTime, 9);
        Assert.Equal(mUnlimited.Age, mUnlimited.SeekerTrack!.LastTime, 9);
        var narrowVel = mNarrow.Vel;
        var narrowTrackTime = mNarrow.SeekerTrack!.LastTime;

        // Phase B - the target swings outside the cone: a hard break to 2.4 km abeam and
        // 800 m ahead (~71° off the missile's axis, still inside the 4 km seeker range -
        // the range gate passes, the cone blocks). The narrow seeker is blind (the cone
        // is taken on the *true* direction - a mechanical field-of-regard limit, not a
        // sensor measurement): its track takes no fix this tick and the missile coasts
        // straight (an IR missile has no midcourse datalink to fall back on). The
        // unlimited seeker keeps tracking through the swing.
        target.Pos = new Vec3(22_400, 20_800, 8_000);
        target.PrevPos = target.Pos;
        sim.Weapons.StepMissiles(0.1);
        Assert.True(mNarrow.State != MissileState.Dead, "the coasting missile is still in flight");
        Assert.Equal(narrowTrackTime, mNarrow.SeekerTrack!.LastTime, 9); // no fix this tick: lock lost
        Assert.Equal(narrowVel.X, mNarrow.Vel.X, 9); // coast: the velocity is untouched
        Assert.Equal(narrowVel.Y, mNarrow.Vel.Y, 9);
        Assert.Equal(narrowVel.Z, mNarrow.Vel.Z, 9);
        Assert.Equal(mUnlimited.Age, mUnlimited.SeekerTrack!.LastTime, 9); // still tracking

        // Phase C - the target re-enters the cone (back to dead ahead, 1.5 km): the
        // narrow seeker re-acquires - the track takes a fresh fix this tick. (The blind
        // window is under the 1 s stale-track gap, so the track is updated rather than
        // reset - the existing re-acquire machinery, L15, doing its job.)
        target.Pos = new Vec3(20_000, 21_500, 8_000);
        target.PrevPos = target.Pos;
        sim.Weapons.StepMissiles(0.1);
        Assert.Equal(mNarrow.Age, mNarrow.SeekerTrack!.LastTime, 9); // re-acquired
    }
}

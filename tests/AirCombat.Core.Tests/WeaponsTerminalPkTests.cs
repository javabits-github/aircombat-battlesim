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
/// The swept proximity fuse and the terminal-Pk model: a fast missile cannot tunnel
/// through the target, miss-distance lethality, the IR rear-hemisphere boost, and
/// the catalogs' lethal radii (J1).
/// </summary>
public class WeaponsTerminalPkTests
{
    // --- Proximity fuse (swept) --------------------------------------------------

    [Fact]
    public void Proximity_Fuse_Detonates_When_The_Missile_Reaches_The_Target()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000)); // 500 m ahead
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        var m = Assert.Single(sim.Missiles);

        // The missile moves ~72 m per tick against an 18 m fuse; the swept fuse must
        // catch the pass even though the missile ends up outside the fuse on a tick.
        for (var i = 0; i < 20 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);

        Assert.Equal(MissileState.Dead, m.State); // the proximity fuse must have detonated
    }

    [Fact]
    public void The_Fuze_Stays_Inert_Until_Its_Arming_Delay_Elapses()
    {
        // F3: the proximity fuze is armed by the setback delay - a missile that reaches the
        // fuze radius before the fuze has armed flies past it undetonated. Every shipped type
        // arms at launch (FuzeArmTime 0 - the gates already carry the arming, T4.3(b)), so
        // this pins the mechanism a sourced delay would engage: inert inside the fuze radius
        // before the delay, armed after it.
        var sim = NewSim();
        var type = new MissileType
        {
            Name = "DelayedFuze", FoxNumber = 1, IsRadarGuided = false,
            Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.95, Proximity = 18,
            SeekerRange = 4_000, SeekerError = 15,
            FuzeArmTime = 5.0, // a representative setback delay (s)
        };
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, -2_000, 8_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = Faction.Blue,
            TargetId = target.Id,
            Pos = target.Pos + new Vec3(0, -10, 0), // 10 m south - inside the 18 m fuze
            Vel = new Vec3(0, 850, 0),              // flying north, straight past it
        };
        sim.Missiles.Add(m);

        // Unarmed: the first ticks cross the fuze radius (Age 0.1-0.3 s < 5.0 s) and the
        // missile flies past undetonated.
        for (var i = 0; i < 3 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);
        Assert.NotEqual(MissileState.Dead, m.State);

        // Armed: with the fuze past its delay, the same fuze-radius crossing detonates
        // (the missile dies on the fuze firing, whatever the Pk roll below it).
        m.Age = type.FuzeArmTime;
        m.Pos = target.Pos + new Vec3(0, -10, 0);
        m.Vel = new Vec3(0, 850, 0);
        sim.Weapons.StepMissiles(0.1);
        Assert.Equal(MissileState.Dead, m.State);
    }

    // --- Oriented aircraft terminal geometry -------------------------------------

    /// <summary>
    /// A direct, legacy-speed missile whose segment passes 2 m above the dimensional
    /// target's top face. The target center is 3 m from that segment, while the oriented
    /// surface is 2 m away; the seeker range is zero so this fixture isolates terminal
    /// geometry from guidance.
    /// </summary>
    private static (BattleSimulation sim, Aircraft target, Missile missile) SurfacePair(
        double proximity, double pk, double maxRange = 28_000,
        double wingspan = 6, double height = 2)
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000),
            model: ConvModel(length: 10, wingspan: wingspan, height: height));
        target.PrevPos = target.Pos; // a directly stepped aircraft has no prior attitude
        sim.Aircraft.Add(target);

        var type = new MissileType
        {
            Name = "SurfaceTest", FoxNumber = 3, IsRadarGuided = true,
            Speed = 700, MaxRange = maxRange, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = pk, Proximity = proximity, LethalRadius = 4,
            SeekerRange = 0, SeekerError = 0, WarheadClass = WarheadClass.Fragmentation,
        };
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = target.Pos + new Vec3(0, -40, 3),
            Vel = new Vec3(0, 700, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);
        return (sim, target, m);
    }

    [Fact]
    public void Dimensional_Target_Fuze_And_Pk_Use_The_Swept_Surface_Distance()
    {
        var (sim, _, m) = SurfacePair(proximity: 3, pk: 0.8);
        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(MissileState.Dead, m.State);
        Assert.Equal(2.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(2.0, shot.Endgame!.MinDistance!.Value, 9);
        Assert.Equal(2.0, shot.Endgame.MissDistanceAtFuze!.Value, 9);
        // The fuze sees d=2 m, not the 3 m center-to-segment distance. With a 4 m
        // fragmentation lethal radius, Pk = 0.8 * 4^3 / (4^3 + 2^3).
        Assert.Equal(0.8 * 64.0 / 72.0, shot.Endgame.PkAtFuze!.Value, 9);
        Assert.True(shot.Outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss);
    }

    [Fact]
    public void Dimensional_Target_Fuze_Miss_Is_Not_An_Expiry()
    {
        var (sim, target, m) = SurfacePair(proximity: 3, pk: 0);
        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(MissileState.Dead, m.State);
        Assert.Equal(ShotOutcome.Miss, shot.Outcome);
        Assert.Equal(2.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(0.0, shot.Endgame!.PkAtFuze!.Value, 9);
        Assert.True(target.Alive);
    }

    [Fact]
    public void Dimensional_Target_Expiry_Keeps_Swept_Approach_Without_Fuze_Pk()
    {
        var (sim, _, m) = SurfacePair(proximity: 1, pk: 0.8, maxRange: 1);
        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(MissileState.Dead, m.State);
        Assert.Equal(ShotOutcome.Expired, shot.Outcome);
        Assert.Equal(2.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(2.0, shot.Endgame!.MinDistance!.Value, 9);
        Assert.Null(shot.Endgame.PkAtFuze);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void Live_Target_Resolution_Fallback_Is_Kept_Without_A_Tracker()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(target);
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = target.Pos + new Vec3(3, 4, 0),
            Vel = Vec3.Zero,
        };

        sim.Weapons.Shots.RecordShot(m, ShotOutcome.Expired, null);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(5.0, shot.ClosestApproach!.Value, 9);
        Assert.Null(shot.Endgame!.MinDistance);
        Assert.Null(shot.Endgame.PkAtFuze);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void Decoyed_Target_Uses_The_Original_Live_Target_Fallback()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(target);
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = null,
            OriginalTargetId = target.Id,
            Decoyed = true,
            Pos = target.Pos + new Vec3(3, 4, 0),
            Vel = Vec3.Zero,
        };

        sim.Weapons.Shots.RecordShot(m, ShotOutcome.Expired, null);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(target.Id, shot.TargetId);
        Assert.True(shot.Decoyed);
        Assert.Equal(5.0, shot.ClosestApproach!.Value, 9);
        Assert.Null(shot.Endgame!.MinDistance);
        Assert.Null(shot.Endgame.PkAtFuze);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void Missing_Or_Dead_Target_Has_No_Resolution_Fallback()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(target);
        target.Alive = false;
        var dead = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = target.Pos + new Vec3(3, 4, 0),
            Vel = Vec3.Zero,
        };
        var missing = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = 999_999,
            OriginalTargetId = 999_999,
            Pos = new Vec3(20_000, 20_000, 8_000),
            Vel = Vec3.Zero,
        };

        sim.Weapons.Shots.RecordShot(dead, ShotOutcome.Expired, null);
        sim.Weapons.Shots.RecordShot(missing, ShotOutcome.Expired, null);

        Assert.Equal(2, sim.ShotRecords.Count);
        Assert.All(sim.ShotRecords, shot =>
        {
            Assert.Null(shot.ClosestApproach);
            Assert.Null(shot.Endgame!.MinDistance);
            Assert.Null(shot.Endgame.PkAtFuze);
            Assert.Null(shot.Endgame.MissDistanceAtFuze);
        });
    }

    [Fact]
    public void Non_Aircraft_Tracker_Updates_On_Every_Live_Target_Tick()
    {
        var sim = NewSim();
        var ship = new Ship(sim.NextId())
        {
            Name = "Tracker Ship", Faction = Faction.Red,
            Pos = new Vec3(20_000, 20_000, 0), MaxSpeed = 0, Speed = 0,
        };
        sim.Ships.Add(ship);
        var type = new MissileType
        {
            Name = "ShipTracker", FoxNumber = 3, IsRadarGuided = true, IsAntiShip = true,
            Speed = 700, MaxRange = 100, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0, Proximity = 1, LethalRadius = 4,
            SeekerRange = 0, SeekerError = 0,
        };
        var m = new Missile(sim.NextId())
        {
            Type = type, LauncherId = -1, Faction = Faction.Blue,
            TargetId = ship.Id, OriginalTargetId = ship.Id,
            Pos = ship.Pos + new Vec3(0, -200, 100), Vel = new Vec3(0, 700, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        sim.Weapons.StepMissiles(0.1); // 164 m away; range budget remains
        sim.Weapons.StepMissiles(0.1); // 116.6 m away; the second tick expires

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Expired, shot.Outcome);
        Assert.Equal(Math.Sqrt(60.0 * 60.0 + 100.0 * 100.0), shot.ClosestApproach!.Value, 6);
        Assert.Equal(shot.ClosestApproach, shot.Endgame!.MinDistance);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void Real_OutOfEnergy_Keeps_Whole_Flight_Approach_Without_Fuze_Telemetry()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(target);
        var type = new MissileType
        {
            Name = "EnergyTelemetry", FoxNumber = 1, IsRadarGuided = false,
            Speed = 700, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.8, Proximity = 3, LethalRadius = 4,
            SeekerRange = 0, SeekerError = 0,
            LaunchMass = 100, PropellantMass = 50,
            BoostThrust = 0, BoostTime = 1, SustainThrust = 0, SustainTime = 1,
            ReferenceArea = 0.02, Cd0 = 0.2, ClMax = 3,
        };
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = target.Pos + new Vec3(0, -100, 0),
            Vel = new Vec3(0, 100, 0), // below the 120 m/s energy floor after burnout
            State = MissileState.Seek,
            Age = type.TotalBurnTime,
            MinDistToTarget = 7, // an earlier pass; the resolution tick is much farther away
        };
        sim.Missiles.Add(m);

        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.OutOfEnergy, shot.Outcome);
        Assert.Equal(7.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(7.0, shot.Endgame!.MinDistance!.Value, 9);
        Assert.Null(shot.Endgame.PkAtFuze);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void First_Tick_Endpoint_At_The_Cutoff_Still_Fires_The_Fuze()
    {
        var (sim, target, m) = SurfacePair(proximity: 3, pk: 0);
        m.Vel = Vec3.Zero;
        m.Pos = target.Pos + new Vec3(0, 0, 3); // exactly two metres above the top face

        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Miss, shot.Outcome);
        Assert.Equal(2.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(2.0, shot.Endgame!.MissDistanceAtFuze!.Value, 9);
    }

    [Fact]
    public void Earlier_Tracker_Does_Not_Hide_A_Rotating_Fuze_Crossing()
    {
        var (sim, target, m) = SurfacePair(proximity: 0.1, pk: 0,
            wingspan: 1, height: 1);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;
        target.Heading = Math.PI / 2;

        // At the endpoints the thin envelope is 2.7 m away. At an intermediate
        // attitude the stationary missile point is inside it, although the initial
        // synchronized samples remain just outside the 0.1 m fuze.
        m.Pos = target.Pos + new Vec3(3.2, 3.2, 0);
        m.Vel = Vec3.Zero;
        m.MinDistToTarget = 10; // an earlier, less close pass; telemetry cutoff is 10 m

        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Miss, shot.Outcome);
        Assert.Equal(0.0, shot.Endgame!.MissDistanceAtFuze!.Value, 9);
        Assert.Equal(0.0, shot.ClosestApproach!.Value, 9);
    }

    [Fact]
    public void Cutoff_Rejection_Preserves_An_Earlier_Tracker_Value_Without_Creating_Fuze_Telemetry()
    {
        var (sim, _, m) = SurfacePair(proximity: 0.5, pk: 0.8, maxRange: 1);
        m.MinDistToTarget = 1; // earlier pass; this tick's two-metre surface is outside the cutoff
        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Expired, shot.Outcome);
        Assert.Equal(1.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(1.0, shot.Endgame!.MinDistance!.Value, 9);
        Assert.Null(shot.Endgame.PkAtFuze);
        Assert.Null(shot.Endgame.MissDistanceAtFuze);
    }

    [Fact]
    public void Shot_Closest_Approach_Retains_A_Closer_Earlier_Pass()
    {
        var (sim, _, m) = SurfacePair(proximity: 3, pk: 0);
        m.MinDistToTarget = 1; // an earlier pass was closer than this tick's 2 m fuze
        sim.Weapons.StepMissiles(0.1);

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Miss, shot.Outcome);
        Assert.Equal(1.0, shot.ClosestApproach!.Value, 9);
        Assert.Equal(1.0, shot.Endgame!.MinDistance!.Value, 9);
        Assert.Equal(2.0, shot.Endgame.MissDistanceAtFuze!.Value, 9);
        Assert.Equal(0.0, shot.Endgame.PkAtFuze!.Value, 9);
    }

    // --- Terminal Pk (T2.2: miss-distance lethality) ------------------------------
    // The terminal Pk is a function of the miss distance and the warhead's lethal radius
    // (Pk = L^2/(L^2 + d^2) x base Pk x weather, plus an IR rear-hemisphere factor), not a
    // flat coin flip. These tests pin the shape of that function: monotonic in the miss
    // distance, 1.0 at a 0 m miss, 0.5 at one lethal radius.

    /// <summary>
    /// A missile of <paramref name="type"/> placed exactly <paramref name="missDistance"/>
    /// from a target, with the target->missile direction at <paramref name="aspectAngle"/>
    /// relative to the target's nose (0 = dead ahead, π = directly behind). The placement
    /// is what <see cref="WeaponsSystem.IrRearHemisphereFactor"/> sees.
    /// </summary>
    private static (Missile m, Aircraft t) TerminalPair(
        BattleSimulation sim, MissileType type, double missDistance,
        double targetHeading = 0, double aspectAngle = 0)
    {
        var t = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000), heading: targetHeading);
        var dir = Vec3.FromHeading(targetHeading + aspectAngle);
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = t.Id,
            Pos = t.Pos + dir * missDistance,
            Vel = dir * -type.Speed,
        };
        return (m, t);
    }

    [Fact]
    public void TerminalPk_Is_Monotonic_In_Miss_Distance()
    {
        var sim = NewSim(); // clear weather -> MissileFactor 1.0
        var type = MissileTypes.Sarh; // radar-guided -> no aspect factor
        var prev = double.MaxValue;
        // Distinct: the declared lethal radius (T2.2(c)) may coincide with a fixed value.
        foreach (var d in new[] { 0.0, 2.0, 5.0, 10.0, type.EffectiveLethalRadius, 20.0, 30.0, 50.0 }
            .Distinct().OrderBy(x => x))
        {
            var (m, t) = TerminalPair(sim, type, d);
            var pk = sim.Weapons.TerminalPk(m, t, d);
            Assert.True(pk < prev,
                $"Expected Pk to fall as the miss distance grows (d={d:F1} m: {pk:F4} was not < {prev:F4})");
            prev = pk;
        }
    }

    [Fact]
    public void A_Zero_Miss_Yields_The_Base_Pk()
    {
        var sim = NewSim(); // clear weather -> MissileFactor 1.0
        foreach (var type in new[] { MissileTypes.Sarh, MissileTypes.Ir })
        {
            var (m, t) = TerminalPair(sim, type, 0.0); // the missile on top of the target
            var pk = sim.Weapons.TerminalPk(m, t, 0.0);
            Assert.True(Math.Abs(pk - type.Pk) < 1e-9,
                $"Expected a 0 m miss to yield the base Pk for {type.Name} (got {pk:F4})");
        }
    }

    [Fact]
    public void Pk_Is_Half_At_One_Lethal_Radius()
    {
        var sim = NewSim();
        var type = MissileTypes.Sarh; // the geometry term is 0.5 at one lethal radius, whatever it is
        var d = type.EffectiveLethalRadius;
        var (m, t) = TerminalPair(sim, type, d);
        Assert.Equal(0.5 * type.Pk, sim.Weapons.TerminalPk(m, t, d), 9);
    }

    [Fact]
    public void A_25m_Miss_With_A_15m_Lethal_Radius_Is_A_Miss()
    {
        // The roadmap acceptance case: a 25 m miss against a 15 m lethal radius.
        var sim = NewSim();
        var type = new MissileType
        {
            Name = "Test ARH", FoxNumber = 3, IsRadarGuided = true,
            Speed = 1_500, MaxRange = 30_000, LaunchRange = 18_000, LockRange = 18_000,
            MaxAspect = 1.0, MaxTurnG = 35, Pk = 0.8, Proximity = 25, LethalRadius = 15,
            SeekerRange = 20_000, SeekerError = 30,
            WarheadClass = WarheadClass.Fragmentation, // the radar-AAM class (mirrors arh.json/sarh.json)
        };
        var (m, t) = TerminalPair(sim, type, 25);
        var pk = sim.Weapons.TerminalPk(m, t, 25);
        // F3: a fragmentation warhead's cubic tail - 15^3/(15^3+25^3) = 3375/19000 ~ 0.178
        // -> well below the base Pk: a miss, not a kill. (Pre-F3 this was the inverse-square
        // 225/850 ~ 0.265; the frag class collapses faster beyond L - the F3 model change,
        // re-derived from the class-aware geometry term.)
        Assert.Equal(0.8 * 3375.0 / 19000.0, pk, 3);
        Assert.True(pk < 0.35 * type.Pk, $"Expected a 25 m miss to be a miss (Pk {pk:F3})");
    }

    [Fact]
    public void Warhead_Class_Sets_The_Falloff_Shape()
    {
        // F3 acceptance: the terminal Pk is sensitive to the warhead class in the expected
        // direction. Three identical radar-guided types (same lethal radius, same base Pk)
        // differing only in class: the fragmentation cubic collapses faster beyond L than
        // the rod/blast inverse-square (a finite frag cloud disperses; a rod ring / blast
        // impulse carries further).
        var sim = NewSim(); // clear weather -> MissileFactor 1.0
        const double L = 10, basePk = 0.8;
        MissileType Classy(WarheadClass warheadClass) => new()
        {
            Name = "Test" + warheadClass, FoxNumber = 3, IsRadarGuided = true,
            Speed = 1_500, MaxRange = 30_000, LaunchRange = 18_000, LockRange = 18_000,
            MaxAspect = 1.0, MaxTurnG = 35, Pk = basePk, Proximity = 25, LethalRadius = L,
            SeekerRange = 20_000, SeekerError = 30, WarheadClass = warheadClass,
        };
        var frag = Classy(WarheadClass.Fragmentation);
        var rod = Classy(WarheadClass.ContinuousRod);
        var blast = Classy(WarheadClass.Blast);

        // At one lethal radius every class is at half Pk - L keeps its meaning as the
        // half-Pk distance whatever the exponent (L^n/(L^n+d^n) = 1/2 at d = L).
        foreach (var type in new[] { frag, rod, blast })
        {
            var (m, t) = TerminalPair(sim, type, L);
            Assert.Equal(0.5 * basePk, sim.Weapons.TerminalPk(m, t, L), 9);
        }

        // Far field (d = 3L): the frag cubic collapses; rod and blast share the historical
        // inverse-square geometry - the expected direction, with the exact model values.
        var dFar = 3 * L;
        var (mf, tf) = TerminalPair(sim, frag, dFar);
        var (mr, tr) = TerminalPair(sim, rod, dFar);
        var (mb, tb) = TerminalPair(sim, blast, dFar);
        var fragPk = sim.Weapons.TerminalPk(mf, tf, dFar);
        var rodPk = sim.Weapons.TerminalPk(mr, tr, dFar);
        var blastPk = sim.Weapons.TerminalPk(mb, tb, dFar);
        Assert.True(fragPk < rodPk,
            $"Expected the fragmentation Pk to fall faster than the rod's at d = 3L (frag {fragPk:F4} ≥ rod {rodPk:F4})");
        Assert.Equal(rodPk, blastPk, 9); // rod and blast are the same inverse-square geometry
        Assert.Equal(basePk / 28.0, fragPk, 9);  // L^3/(L^3+(3L)^3) = 1/28
        Assert.Equal(basePk / 10.0, rodPk, 9);   // L^2/(L^2+(3L)^2) = 1/10

        // Near field (d = L/2): the frag cloud is denser than inverse-square just inside
        // the radius - the cubic term sits marginally *above* L^2/(L^2+d^2) there (the
        // documented near-field effect; it reverses past L).
        var dNear = L / 2;
        var (mn, tn) = TerminalPair(sim, frag, dNear);
        var (mn2, tn2) = TerminalPair(sim, rod, dNear);
        Assert.True(sim.Weapons.TerminalPk(mn, tn, dNear) > sim.Weapons.TerminalPk(mn2, tn2, dNear),
            "Expected the frag cloud to be denser than inverse-square just inside L");

        // The rod/blast classes keep the historical product form L^2/(L^2+d^2) exactly (the
        // pre-F3 geometry, bit-identical for the closed AIM-120D anchor and the SEAD leg).
        var (mh, th) = TerminalPair(sim, rod, 17);
        Assert.Equal(basePk * 100.0 / 389.0, sim.Weapons.TerminalPk(mh, th, 17), 9);
    }

    [Fact]
    public void Built_In_Types_Mirror_Their_Data_Files_Warhead_Classes()
    {
        // The built-ins are the code-side mirrors of the generic data files: the F3 class
        // assignment - the three AAM generics are fragmentation (the small HE warheads),
        // the SAM is blast (the large HE class).
        Assert.Equal(WarheadClass.Fragmentation, MissileTypes.Ir.WarheadClass);
        Assert.Equal(WarheadClass.Fragmentation, MissileTypes.Sarh.WarheadClass);
        Assert.Equal(WarheadClass.Fragmentation, MissileTypes.Arh.WarheadClass);
        Assert.Equal(WarheadClass.Blast, MissileTypes.Sam.WarheadClass);
    }

    [Fact]
    public void Ir_Rear_Aspect_Boosts_The_Terminal_Pk()
    {
        // An IR missile approaching from behind the target has a clear view of the
        // high-IR-signature tail/engines - a rear-aspect shot is a good kill.
        var sim = NewSim();
        var type = MissileTypes.Ir;
        const double d = 10;
        var (front, frontTarget) = TerminalPair(sim, type, d, aspectAngle: 0);      // dead ahead
        var (rear, rearTarget) = TerminalPair(sim, type, d, aspectAngle: Math.PI);  // directly behind
        var frontPk = sim.Weapons.TerminalPk(front, frontTarget, d);
        var rearPk = sim.Weapons.TerminalPk(rear, rearTarget, d);
        Assert.True(rearPk > frontPk, $"Expected the rear-aspect shot to be a better kill (rear {rearPk:F3} ≤ front {frontPk:F3})");
        Assert.Equal(1.25 * frontPk, rearPk, 9);
    }

    [Fact]
    public void Radar_Missiles_Are_Aspect_Insensitive()
    {
        var sim = NewSim();
        var type = MissileTypes.Sarh;
        const double d = 10;
        var (front, frontTarget) = TerminalPair(sim, type, d, aspectAngle: 0);
        var (rear, rearTarget) = TerminalPair(sim, type, d, aspectAngle: Math.PI);
        Assert.Equal(
            sim.Weapons.TerminalPk(front, frontTarget, d),
            sim.Weapons.TerminalPk(rear, rearTarget, d), 9);
    }

    [Fact]
    public void Bad_Weather_Degrades_The_Terminal_Pk()
    {
        var sim = NewSim(weather: new Weather { Precipitation = 1.0, CloudCover = 1.0 });
        // MissileFactor = 1 - 0.4*precip - 0.2*cloud = 0.4 in a full storm.
        var type = MissileTypes.Sarh;
        var (m, t) = TerminalPair(sim, type, 0.0);
        Assert.Equal(0.4 * type.Pk, sim.Weapons.TerminalPk(m, t, 0.0), 9);
    }

    [Fact]
    public void EffectiveLethalRadius_Defaults_To_70pct_Of_The_Fuse_Radius()
    {
        // The built-ins all declare a lethal radius (T2.2(c)), so the default is exercised
        // with a type that does not.
        var undeclared = new MissileType
        {
            Name = "NoLethal", FoxNumber = 1, IsRadarGuided = false,
            Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.95, Proximity = 18,
            SeekerRange = 4_000, SeekerError = 15,
        };
        Assert.Equal(18 * 0.7, undeclared.EffectiveLethalRadius, 9); // proximity 18, none declared
        var declared = new MissileType
        {
            Name = "Test", FoxNumber = 3, IsRadarGuided = true,
            Speed = 1_500, MaxRange = 30_000, LaunchRange = 18_000, LockRange = 18_000,
            MaxAspect = 1.0, MaxTurnG = 35, Pk = 0.8, Proximity = 25, LethalRadius = 15,
            SeekerRange = 20_000, SeekerError = 30,
        };
        Assert.Equal(15, declared.EffectiveLethalRadius, 9); // the declared value wins
    }
}

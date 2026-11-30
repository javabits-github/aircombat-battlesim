using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the per-aircraft electronic-warfare / self-protection suite: the RWR
/// (passive warning when an enemy radar has a track on us) and the countermeasures
/// (flares vs IR, chaff vs radar) that are deployed automatically when a missile is close.
/// </summary>
public class ElectronicWarfareTests
{
    [Fact]
    public void Rwr_Alerts_When_Tracked_By_Enemy_Radar()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        // The observer's radar puts a track on the target…
        sim.Sensors.UpdateContacts();
        // …so the target's RWR (which hears the enemy's emissions, not its data link) alerts.
        var ew = sim.GetEwSuite(target.Id)!;
        ew.Update(sim);

        Assert.True(ew.RwrAlert, "Expected the RWR to alert when tracked by an enemy radar");
        Assert.Equal(observer.Id, ew.RwrTrackerId);
    }

    [Fact]
    public void Rwr_Stays_Quiet_When_Not_Tracked()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 5_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(30_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        // The observer's radar (5 km) does not reach the target (30 km), so no track, no alert.
        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(target.Id)!;
        ew.Update(sim);

        Assert.False(ew.RwrAlert, "Expected no RWR alert when the enemy radar does not reach us");
    }

    [Fact]
    public void Flares_Are_Deployed_When_An_Ir_Missile_Is_Close()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(), loadout: new Loadout(flares: 100, chaff: 100));
        a.Skill = 1.0;
        sim.Aircraft.Add(a);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile inbound, within the 1000 m countermeasure band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        var flaresBefore = a.Loadout.Flares;
        sim.GetEwSuite(a.Id)!.Update(sim);

        // The flare is always consumed when an IR missile is close (the decoy roll is
        // probabilistic, but the deployment is not) — so the inventory must drop.
        Assert.True(a.Loadout.Flares < flaresBefore,
            $"Expected flares to be deployed against the inbound IR missile ({flaresBefore} -> {a.Loadout.Flares})");
    }

    [Fact]
    public void No_Countermeasures_When_No_Missile_Is_Close()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(), loadout: new Loadout(flares: 100, chaff: 100));
        sim.Aircraft.Add(a);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // A missile far away (beyond the 1000 m band) does not trigger countermeasures.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(5_000, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        var flaresBefore = a.Loadout.Flares;
        sim.GetEwSuite(a.Id)!.Update(sim);

        Assert.Equal(flaresBefore, a.Loadout.Flares); // no flares spent on a distant missile
    }

    // --- Decoy → re-acquire loop (R7) ----------------------------------------------

    [Fact]
    public void A_Missile_Is_Bursted_At_Most_Once()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000), model: ConvModel(), loadout: new Loadout(flares: 100));
        a.PrevPos = a.Pos;
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile within the 1 km countermeasure band, inbound on the aircraft.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Blue,
            TargetId = a.Id,
            OriginalTargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = Vec3.Zero,
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // Run the EW suite several ticks. The _bursted set ensures the missile is bursted
        // at most once, so the flares drop by exactly BurstSize (3) regardless of whether
        // the decoy roll succeeds — the probabilistic outcome must not affect the inventory.
        for (var i = 0; i < 5; i++)
            ew.Update(sim);

        Assert.Equal(100 - 3, a.Loadout.Flares); // exactly one burst of 3 flares
    }

    // --- Decoy probability (T2.2b: geometry-based) ----------------------------------
    // The decoy roll is a function of the engagement geometry (aspect, angle-off, range),
    // not a flat skill roll. The tests pin each factor: flares prefer the rear hemisphere,
    // chaff the front; a closing missile is harder to decoy than a crossing one; the
    // closer the missile, the harder; and skill is a modest multiplier.

    private static Aircraft NewDefender(BattleSimulation sim, double skill = 0.5)
    {
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), skill: skill);
        sim.Aircraft.Add(a);
        return a;
    }

    private static Missile InboundMissile(BattleSimulation sim, MissileType type, Vec3 pos, Vec3 vel, int targetId) => new(sim.NextId())
    {
        Type = type,
        LauncherId = 999,
        Faction = Faction.Red,
        TargetId = targetId,
        Pos = pos,
        Vel = vel,
    };

    [Fact]
    public void Ir_Decoys_More_Easily_From_Behind()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        // Same range (800 m), same closing velocity, mirrored aspect.
        var mFront = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var mRear = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), a.Id);
        var front = ElectronicWarfareSuite.DecoyProbability(mFront, a, mFront.Pos);
        var rear = ElectronicWarfareSuite.DecoyProbability(mRear, a, mRear.Pos);
        Assert.True(rear > front,
            $"Expected the rear-aspect IR shot to be easier to decoy (rear {rear:F3} ≤ front {front:F3})");
        Assert.Equal(3.0 * front, rear, 9); // the aspect factor is ×1.5 / ×0.5
    }

    [Fact]
    public void Radar_Decoys_More_Easily_From_Ahead()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        var mFront = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var mRear = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), a.Id);
        var front = ElectronicWarfareSuite.DecoyProbability(mFront, a, mFront.Pos);
        var rear = ElectronicWarfareSuite.DecoyProbability(mRear, a, mRear.Pos);
        Assert.True(front > rear,
            $"Expected the front-aspect radar shot to be easier to decoy (front {front:F3} ≤ rear {rear:F3})");
        Assert.Equal(3.0 * rear, front, 9); // the aspect factor is ×1.5 / ×0.5
    }

    [Fact]
    public void DecoyProbability_Falls_As_The_Missile_Closes()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        // Same aspect (dead ahead) and same closing velocity; only the range differs.
        var far = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var near = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 250, 8_000), new Vec3(0, -100, 0), a.Id);
        var pFar = ElectronicWarfareSuite.DecoyProbability(far, a, far.Pos);
        var pNear = ElectronicWarfareSuite.DecoyProbability(near, a, near.Pos);
        Assert.True(pNear < pFar, $"Expected the closer missile to be harder to decoy (near {pNear:F3} ≥ far {pFar:F3})");
        Assert.Equal(0.5 * pFar, pNear, 9); // range factor: min(1, 250/500) = 0.5 vs 1.0
    }

    [Fact]
    public void A_Closing_Missile_Is_Harder_To_Decoy_Than_A_Crossing_One()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        // Same position (dead ahead), same speed: one flies at the defender, one across.
        var closing = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var crossing = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(100, 0, 0), a.Id);
        var pClosing = ElectronicWarfareSuite.DecoyProbability(closing, a, closing.Pos);
        var pCrossing = ElectronicWarfareSuite.DecoyProbability(crossing, a, crossing.Pos);
        Assert.True(pCrossing > pClosing,
            $"Expected the crossing missile to be easier to decoy (crossing {pCrossing:F3} ≤ closing {pClosing:F3})");
        Assert.Equal(pClosing / 0.75, pCrossing, 9); // the angle-off factor is ×0.75 / ×1.0
    }

    [Fact]
    public void DecoyProbability_Scales_With_Skill()
    {
        var sim = NewSim();
        var aLow = NewDefender(sim, skill: 0.0);
        var aHigh = NewDefender(sim, skill: 1.0);
        // Same geometry for both (dead side, crossing): only the skill differs.
        var mLow = InboundMissile(sim, MissileTypes.Ir, new Vec3(800, 0, 8_000), new Vec3(100, 0, 0), aLow.Id);
        var mHigh = InboundMissile(sim, MissileTypes.Ir, new Vec3(800, 0, 8_000), new Vec3(100, 0, 0), aHigh.Id);
        var pLow = ElectronicWarfareSuite.DecoyProbability(mLow, aLow, mLow.Pos);
        var pHigh = ElectronicWarfareSuite.DecoyProbability(mHigh, aHigh, mHigh.Pos);
        Assert.Equal(1.2 * pLow, pHigh, 9); // the skill factor is ×1.0 / ×1.2
    }

    [Fact]
    public void DecoyProbability_Stays_Within_Probability_Bounds()
    {
        var sim = NewSim();
        var a = NewDefender(sim, skill: 1.0);
        var cases = new (MissileType type, Vec3 pos, Vec3 vel)[]
        {
            (MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0)),   // head-on, closing
            (MissileTypes.Ir, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0)),   // rear, closing
            (MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0)), // front, closing
            (MissileTypes.Sarh, new Vec3(10, 0, 8_000), new Vec3(0, -100, 0)),  // 10 m away
            (MissileTypes.Ir, new Vec3(0, -1000, 8_000), new Vec3(100, 0, 0)),  // rear, crossing, far
        };
        foreach (var (type, pos, vel) in cases)
        {
            var m = InboundMissile(sim, type, pos, vel, a.Id);
            var p = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos);
            Assert.InRange(p, 0.0, 1.0); // the failure message prints the value and bounds
        }
    }

    // --- X10: the MAW / RWR position estimates (R8) --------------------------------
    // The MAW and RWR are passive sensors: they measure a bearing + rough range, not the
    // exact position. The pilot's evade (MAW) and SAM-site avoidance (RWR) steer on these
    // estimates, not on the true positions — so the evasion is honest and carries the
    // sensor's bearing/range error. These tests pin that the estimates are populated and
    // close to the true positions (R8: they were never directly asserted, only their
    // downstream effect on the pilot's maneuvers).

    [Fact]
    public void The_Maw_Estimate_Is_Close_To_The_Missiles_True_Position()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile inbound, 500 m east (same altitude, within the 7 km MAW range).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        ew.Update(sim);

        var est = Assert.NotNull(ew.InboundMissileEstimate);
        var dist = (est - m.Pos).Length;
        Assert.True(dist < 500,
            $"The MAW estimate should be close to the missile's true position (got {dist:F0} m off)");
    }

    [Fact]
    public void The_GroundRwr_Estimate_Is_Close_To_The_Sites_True_Position()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 1_000), model: ConvModel());
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // A ground radar (blue) that has a track on the aircraft.
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Blue,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        radar.Contacts.Add(new Contact
        {
            TargetId = a.Id,
            EstimatedPosition = a.Pos,
            Range = (a.Pos - radar.Position).Length,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        sim.BuildRwrPictures();
        ew.Update(sim);

        var est = Assert.NotNull(ew.GroundRwrEstimate);
        var dist = (est - radar.Position).Length;
        Assert.True(dist < 1_000,
            $"The RWR estimate should be close to the site's true position (got {dist:F0} m off)");
    }

    // --- Emission control (T2.4b): the jammer respects the radar state --------------
    // A stealth airframe flying silent (radar off) also keeps its jammer dark: jamming is
    // an active emission, and a pilot who went silent to stay undetected does not switch
    // on a louder transmitter than the radar. The one exception is a life-threatening
    // inbound missile (self-protection beats stealth). For non-stealth airframes (radar
    // always on) the new gate term is a no-op.

    /// <summary>
    /// A blue radar observer that tracks <paramref name="a"/> (a red airframe with a
    /// jammer) at 10 km, with the EW suite registered on <paramref name="a"/>.
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft a) JammingPair(AircraftModel model)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: model, heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(a);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        return (sim, observer, a);
    }

    [Fact]
    public void A_Silent_Stealth_Jet_Does_Not_Jam_On_A_Rwr_Alone()
    {
        // The enemy radar still tracks the jet (its RCS is conventional here — stealth
        // shaping and emission control are independent), so the RWR alerts; but a jet
        // flying silent keeps its jammer dark, and a silent jet is not jamming.
        var (sim, observer, a) = JammingPair(ConvModel(jammerRange: 35_000, stealth: true));

        a.RadarOn = false; // silent running
        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(a.Id)!;
        ew.Update(sim);

        Assert.True(ew.RwrAlert, "the enemy radar still tracks the jet");
        Assert.False(ew.Jamming, "a silent stealth jet must not jam on a RWR alert alone");

        a.RadarOn = true; // committed: the radar (and the jammer) come back
        sim.Sensors.UpdateContacts();
        ew.Update(sim);

        Assert.True(ew.Jamming, "a radar-on jet jams when tracked (as before)");
    }

    [Fact]
    public void A_Silent_Stealth_Jet_Jams_When_A_Missile_Is_Inbound()
    {
        // Self-protection beats stealth: a silent stealth jet with an inbound missile
        // still turns its jammer on (the one exception to the emission discipline).
        var (sim, observer, a) = JammingPair(ConvModel(jammerRange: 35_000, stealth: true));

        // A radar-guided missile inbound on the silent jet, 1 km behind it (inside the
        // 7 km MAW range).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Sarh,
            LauncherId = observer.Id,
            Faction = Faction.Blue,
            TargetId = a.Id,
            Pos = new Vec3(9_000, 0, 8_000),
            Vel = new Vec3(100, 0, 0),
        };
        sim.Missiles.Add(m);

        a.RadarOn = false; // silent, but under attack
        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(a.Id)!;
        ew.Update(sim);

        Assert.NotNull(ew.InboundMissile); // the MAW sees the inbound missile
        Assert.True(ew.Jamming, "an inbound missile overrides the emission discipline");
    }

    [Fact]
    public void Non_Stealth_Jamming_Is_Unchanged_By_Emission_Control()
    {
        // For a non-stealth airframe the radar is always on, so the emission-control term
        // in the jammer gate is a no-op: jam while tracked, quiet when not — exactly the
        // pre-T2.4b behaviour.
        var (sim, observer, a) = JammingPair(ConvModel(jammerRange: 35_000));

        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(a.Id)!;
        ew.Update(sim);

        Assert.True(ew.RwrAlert, "the enemy radar tracks the non-stealth jet");
        Assert.True(ew.Jamming, "a tracked non-stealth jet jams (as before)");
    }
}

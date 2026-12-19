using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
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

        // The observer's radar puts a track on the target...
        sim.Sensors.UpdateContacts();
        // ...so the target's RWR (which hears the enemy's emissions, not its data link) alerts.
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
        // probabilistic, but the deployment is not) - so the inventory must drop.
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

    // --- Decoy -> re-acquire loop (R7) ----------------------------------------------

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
        // the decoy roll succeeds - the probabilistic outcome must not affect the inventory.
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
        var front = ElectronicWarfareSuite.DecoyProbability(mFront, a, mFront.Pos, ElectronicWarfareSuite.BurstSize);
        var rear = ElectronicWarfareSuite.DecoyProbability(mRear, a, mRear.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(rear > front,
            $"Expected the rear-aspect IR shot to be easier to decoy (rear {rear:F3} ≤ front {front:F3})");
        Assert.Equal(3.0 * front, rear, 9); // the aspect factor is x1.5 / x0.5
    }

    [Fact]
    public void The_Ir_Launch_Gate_And_The_Flare_Model_Read_The_Same_Aspect_Geometry()
    {
        // T4.3(b) coherence: the launch gate and the T2.2b flare model read the *same*
        // target-as-seen geometry with the *same* sign convention - the exhaust side is
        // the hot side. From behind, the seeker locks at full range (and the fuze boosts
        // Pk for the rear hemisphere), and the defender's flares are most effective (x1.5);
        // nose-on, the seeker locks at 0.4x (long-range head-on shots are refused at the
        // gate), and the flares are weakest (x0.5). If either side ever flips its aspect
        // convention - or the gate grows a different one - this test fails: the two sides
        // must agree on which aspects are good IR shots.
        var sim = NewSim();
        var defender = NewDefender(sim); // heading 0 (north), the convention the decoy tests pin
        // The inbound IR missile at the same range (800 m) and closing rate, mirrored:
        // a tail chase (from behind, flying north) and a head-on (from ahead, flying south).
        var tailChase = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), defender.Id);
        var headOn = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), defender.Id);

        // The gate side: the seeker lock range for a launcher at the missile's position,
        // reading the defender's true geometry (the gate itself reads the estimate).
        var lockTail = IrPhysics.SeekerLockRange(MissileTypes.Ir.LockRange,
            IrPhysics.SignatureAspect(tailChase.Pos, defender.Pos, defender.Heading), 1.0);
        var lockHeadOn = IrPhysics.SeekerLockRange(MissileTypes.Ir.LockRange,
            IrPhysics.SignatureAspect(headOn.Pos, defender.Pos, defender.Heading), 1.0);

        // The flare side: the defender's burst success probability at each geometry.
        var pTail = ElectronicWarfareSuite.DecoyProbability(tailChase, defender, tailChase.Pos, ElectronicWarfareSuite.BurstSize);
        var pHeadOn = ElectronicWarfareSuite.DecoyProbability(headOn, defender, headOn.Pos, ElectronicWarfareSuite.BurstSize);

        Assert.Equal(MissileTypes.Ir.LockRange, lockTail, 9); // tail chase: the plume faces the launcher - full lock
        Assert.Equal(0.4 * MissileTypes.Ir.LockRange, lockHeadOn, 9); // head-on: the cold nose - 0.4x lock
        Assert.True(pTail > pHeadOn,
            $"The flare model must favour the rear hemisphere (tail {pTail:F3} ≤ head-on {pHeadOn:F3})");
        Assert.Equal(3.0 * pHeadOn, pTail, 9); // same x1.5 / x0.5 aspect factor the decoy tests pin
    }

    [Fact]
    public void Radar_Decoys_More_Easily_From_Ahead()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        var mFront = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var mRear = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), a.Id);
        var front = ElectronicWarfareSuite.DecoyProbability(mFront, a, mFront.Pos, ElectronicWarfareSuite.BurstSize);
        var rear = ElectronicWarfareSuite.DecoyProbability(mRear, a, mRear.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(front > rear,
            $"Expected the front-aspect radar shot to be easier to decoy (front {front:F3} ≤ rear {rear:F3})");
        Assert.Equal(3.0 * rear, front, 9); // the aspect factor is x1.5 / x0.5
    }

    [Fact]
    public void DecoyProbability_Falls_As_The_Missile_Closes()
    {
        var sim = NewSim();
        var a = NewDefender(sim);
        // Same aspect (dead ahead) and same closing velocity; only the range differs.
        var far = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var near = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, 250, 8_000), new Vec3(0, -100, 0), a.Id);
        var pFar = ElectronicWarfareSuite.DecoyProbability(far, a, far.Pos, ElectronicWarfareSuite.BurstSize);
        var pNear = ElectronicWarfareSuite.DecoyProbability(near, a, near.Pos, ElectronicWarfareSuite.BurstSize);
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
        var pClosing = ElectronicWarfareSuite.DecoyProbability(closing, a, closing.Pos, ElectronicWarfareSuite.BurstSize);
        var pCrossing = ElectronicWarfareSuite.DecoyProbability(crossing, a, crossing.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(pCrossing > pClosing,
            $"Expected the crossing missile to be easier to decoy (crossing {pCrossing:F3} ≤ closing {pClosing:F3})");
        Assert.Equal(pClosing / 0.75, pCrossing, 9); // the angle-off factor is x0.75 / x1.0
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
        var pLow = ElectronicWarfareSuite.DecoyProbability(mLow, aLow, mLow.Pos, ElectronicWarfareSuite.BurstSize);
        var pHigh = ElectronicWarfareSuite.DecoyProbability(mHigh, aHigh, mHigh.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.Equal(1.2 * pLow, pHigh, 9); // the skill factor is x1.0 / x1.2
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
            var p = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, ElectronicWarfareSuite.BurstSize);
            Assert.InRange(p, 0.0, 1.0); // the failure message prints the value and bounds
        }
    }

    // --- F4: countermeasure discrimination by seeker type ---------------------------
    // F4 replaces the single flat burst-probability with per-seeker physics. An IR seeker
    // (Fox 1) is seduced by flares - aspect x altitude (a cold sky background) x thrust (an
    // afterburning plume outshines the flare) x burst count (more competing sources, and a
    // depleted loadout presents a weaker burst). A radar seeker's chaff is a centroid-vs-
    // range-gate competition: the cloud's RCS share of the return pulls the track off the
    // target, and an active seeker's ECCM discriminates the decelerating cloud from the
    // flying target. Acceptance: the IR Pk responds to aspect and flare count; the SARH Pk
    // responds to chaff and geometry. The ratios below are exact because every compared
    // pair holds the other factors constant.

    [Fact]
    public void The_Flare_Burst_Size_Responds()
    {
        // IR Pk responds to the flare count: a bigger burst presents more competing IR
        // sources, so it is harder to discriminate - and a depleted loadout (fewer flares
        // left) presents a weaker burst, so the IR Pk rises late in a battle.
        var sim = NewSim();
        var a = NewDefender(sim);
        var m = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), a.Id);
        var p1 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, 1);
        var p2 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, 2);
        var p3 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(p1 < p2 && p2 < p3,
            $"The burst count must respond monotonically (1:{p1:F3} 2:{p2:F3} 3:{p3:F3})");
        // The ramp is linear from the floor (one flare) to 1.0 (a full burst): one flare is
        // FlareBurstFloor of a full burst's seduction.
        Assert.Equal(Tuning.Countermeasures.FlareBurstFloor * p3, p1, 9);
    }

    [Fact]
    public void An_Afterburning_Plume_Outshines_The_Flares()
    {
        // IR seduction of an afterburning jet is harder: the plume is a far brighter IR
        // source than the flare, so the flare must outshine it to win the amplitude
        // discrimination (FlareAfterburnerMask). Dry thrust is the baseline.
        var sim = NewSim();
        var aDry = NewDefender(sim);
        var aAb = NewDefender(sim);
        aAb.Afterburner = true;
        var m = InboundMissile(sim, MissileTypes.Ir, new Vec3(0, -800, 8_000), new Vec3(0, 100, 0), aDry.Id);
        var pDry = ElectronicWarfareSuite.DecoyProbability(m, aDry, m.Pos, ElectronicWarfareSuite.BurstSize);
        var pAb = ElectronicWarfareSuite.DecoyProbability(m, aAb, m.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(pAb < pDry,
            $"The afterburning defender must be harder to seduce (ab {pAb:F3} ≥ dry {pDry:F3})");
        Assert.Equal(Tuning.Countermeasures.FlareAfterburnerMask * pDry, pAb, 9);
    }

    [Fact]
    public void Flares_Seduce_Better_With_Altitude()
    {
        // A cold, clean sky background at altitude lets the flare stand out as a hot point
        // source (FlareAltitudeGain, saturating at FlareAltRefAlt); near the ground the
        // warm background and ground clutter mask it.
        var sim = NewSim();
        var aLow = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 2_000));
        var aHigh = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 12_000));
        sim.Aircraft.Add(aLow); sim.Aircraft.Add(aHigh);
        // Each defender gets its own missile at the *same relative* offset (800 m astern,
        // at the defender's own altitude), so the line-of-sight geometry is identical and
        // only the defender's altitude - hence the background-contrast factor - differs.
        var mLow = InboundMissile(sim, MissileTypes.Ir, aLow.Pos + new Vec3(0, -800, 0), new Vec3(0, 100, 0), aLow.Id);
        var mHigh = InboundMissile(sim, MissileTypes.Ir, aHigh.Pos + new Vec3(0, -800, 0), new Vec3(0, 100, 0), aHigh.Id);
        var pLow = ElectronicWarfareSuite.DecoyProbability(mLow, aLow, mLow.Pos, ElectronicWarfareSuite.BurstSize);
        var pHigh = ElectronicWarfareSuite.DecoyProbability(mHigh, aHigh, mHigh.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(pHigh > pLow,
            $"Altitude must help the flare (high {pHigh:F3} ≤ low {pLow:F3})");
        // The gain saturates above the reference altitude: 2000 m is at 0.2 of the ramp,
        // 12000 m is saturated - the ratio is (1 + gain) / (1 + 0.2 * gain).
        var gain = Tuning.Countermeasures.FlareAltitudeGain;
        Assert.Equal(pLow * (1.0 + gain) / (1.0 + 0.2 * gain), pHigh, 9);
    }

    [Fact]
    public void The_Chaff_Burst_Size_Responds()
    {
        // SARH Pk responds to the chaff: a bigger burst is a brighter cloud, so its share
        // of the total return (cloud vs the target's own RCS) grows and the centroid is
        // pulled further off the target.
        var sim = NewSim();
        var a = NewDefender(sim);
        var m = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var p1 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, 1);
        var p2 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, 2);
        var p3 = ElectronicWarfareSuite.DecoyProbability(m, a, m.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(p1 < p2 && p2 < p3,
            $"The chaff burst count must respond monotonically (1:{p1:F3} 2:{p2:F3} 3:{p3:F3})");
        // The cloud share is σ_cloud/(σ_cloud + σ_target) with σ_target = 1 (the fixture's
        // RCS): 8/9 -> 16/17 -> 24/25, so a full burst is (24/25)/(8/9) of a single strip.
        Assert.Equal(p1 * 27.0 / 25.0, p3, 9);
    }

    [Fact]
    public void The_Active_Seeker_Discriminates_The_Cloud()
    {
        // The per-seeker-type discrimination: an active seeker (Fox 3, fire-and-forget)
        // carries ECCM - Doppler separates the decelerating, wind-drifting cloud from the
        // target that keeps flying at speed - so the same chaff burst pulls it far less
        // than the semi-active seeker (Fox 2). This is the F0 baseline's headline made
        // explicit (the ARH decoyed ~0.8% vs the SARH ~30%): F4 turns it from pure
        // geometry into an explicit model term.
        var sim = NewSim();
        var a = NewDefender(sim);
        var mSarh = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var mArh = InboundMissile(sim, MissileTypes.Arh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), a.Id);
        var pSarh = ElectronicWarfareSuite.DecoyProbability(mSarh, a, mSarh.Pos, ElectronicWarfareSuite.BurstSize);
        var pArh = ElectronicWarfareSuite.DecoyProbability(mArh, a, mArh.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(pArh < pSarh,
            $"The active seeker must discriminate the cloud (arh {pArh:F3} ≥ sarh {pSarh:F3})");
        Assert.Equal(Tuning.Countermeasures.ArhChaffDiscrimination * pSarh, pArh, 9);
    }

    [Fact]
    public void A_Brighter_Target_Resists_The_Cloud()
    {
        // The centroid competition's other side: the cloud's pull is its *share* of the
        // total return, so a target with a larger (brighter) RCS - the aspect-aware RCS of
        // G1 - competes harder and resists the pull. Same cloud, same geometry, only the
        // target's RCS differs.
        var sim = NewSim();
        var aConv = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(rcs: 1.0));
        var aBright = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(rcs: 24.0));
        sim.Aircraft.Add(aConv); sim.Aircraft.Add(aBright);
        var m = InboundMissile(sim, MissileTypes.Sarh, new Vec3(0, 800, 8_000), new Vec3(0, -100, 0), aConv.Id);
        var pConv = ElectronicWarfareSuite.DecoyProbability(m, aConv, m.Pos, ElectronicWarfareSuite.BurstSize);
        var pBright = ElectronicWarfareSuite.DecoyProbability(m, aBright, m.Pos, ElectronicWarfareSuite.BurstSize);
        Assert.True(pBright < pConv,
            $"A brighter target must resist the cloud (bright {pBright:F3} ≥ conv {pConv:F3})");
        // Full-burst cloud = 24 m^2: share 24/(24+1) = 0.96 conventional vs 24/(24+24) = 0.5.
        Assert.Equal(pConv * 25.0 / 48.0, pBright, 9); // 0.5 / 0.96 = 25/48
    }

    // --- X10: the MAW / RWR position estimates (R8) --------------------------------
    // The MAW and RWR are passive sensors: they measure a bearing + rough range, not the
    // exact position. The pilot's evade (MAW) and SAM-site avoidance (RWR) steer on these
    // estimates, not on the true positions - so the evasion is honest and carries the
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

        // An IR missile inbound, 500 m east (same altitude, within the 7 km MAW range) -
        // seeker active (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        ew.Update(sim);

        var est = Assert.NotNull(ew.InboundMissileEstimate);
        var dist = (est - m.Pos).Length;
        Assert.True(dist < 500,
            $"The MAW estimate should be close to the missile's true position (got {dist:F0} m off)");
    }

    [Fact]
    public void The_Maw_Cues_Only_A_Seeker_Active_Missile()
    {
        // N5's emission gate: a coasting missile (pre-activation, silent - the first
        // 1.2 s of flight) is not cued; the warning starts when the seeker activates.
        // Same missile, same range: the seeker state is the whole difference.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(a);

        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(3_000, 0, 8_000), // 3 km east - inside the 7 km band
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        Assert.Null(sim.IncomingMissileOn(a.Id));   // coasting: silent, not cued
        m.State = MissileState.Seek;                // the seeker activates
        Assert.Same(m, sim.IncomingMissileOn(a.Id)); // now cued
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
    /// jammer) at 10 km, with the EW suite registered on <paramref name="a"/>. The
    /// airframe's <c>JammerOn</c> is preset to the pilot's intent (T3.2(b): the pilot
    /// schedules the jammer) - these unit tests drive the suite directly, without a
    /// pilot; the pilot-driven scheduling itself is pinned in the section below.
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft a) JammingPair(AircraftModel model)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: model, heading: Math.PI / 2);
        a.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        sim.Aircraft.Add(observer); sim.Aircraft.Add(a);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        return (sim, observer, a);
    }

    [Fact]
    public void A_Silent_Stealth_Jet_Does_Not_Jam_On_A_Rwr_Alone()
    {
        // The enemy radar still tracks the jet (its RCS is conventional here - stealth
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
        // 7 km MAW range) - seeker active (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Sarh,
            LauncherId = observer.Id,
            Faction = Faction.Blue,
            TargetId = a.Id,
            Pos = new Vec3(9_000, 0, 8_000),
            Vel = new Vec3(100, 0, 0),
            State = MissileState.Seek,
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
        // in the jammer gate is a no-op: jam while tracked, quiet when not - exactly the
        // pre-T2.4b behaviour.
        var (sim, observer, a) = JammingPair(ConvModel(jammerRange: 35_000));

        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(a.Id)!;
        ew.Update(sim);

        Assert.True(ew.RwrAlert, "the enemy radar tracks the non-stealth jet");
        Assert.True(ew.Jamming, "a tracked non-stealth jet jams (as before)");
    }

    // --- Burn-through (T3.2(a)): range-dependent jamming ---------------------------
    // The jammer's effect now depends on the geometry: the radar's effective range against
    // a jamming target is the burn-through radius, and the track quality degrades with the
    // jamming load. The one-tick lag is exercised by every test below: detect (jammer
    // still dark) -> EW update (jammer on) -> detect (jammed).

    [Fact]
    public void BurnThrough_At_The_Predicted_Range()
    {
        // Roadmap T3.2: the radar must lose the jamming target exactly where the model
        // predicts - at the burn-through radius. A 30 kW jammer on a conventional (1 m^2)
        // target against a 45 km radar: the return must beat noise + jamming, and the
        // predicted radius sits strictly inside the unjammed range.
        const double power = 30_000;
        var rbt = JammingPhysics.BurnThroughRange(45_000, power, JammingPhysics.AirSensitivity);
        Assert.InRange(rbt, 10_000, 44_999);

        // Inside the predicted radius: the return still wins, the target stays in the picture.
        var simIn = NewSim();
        var obsIn = NewAircraft(simIn, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var tgtIn = NewAircraft(simIn, Faction.Red, new Vec3(rbt * 0.8, 0, 8_000),
            model: ConvModel(jammerRange: 60_000, jammerPower: power));
        tgtIn.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        simIn.Aircraft.Add(obsIn); simIn.Aircraft.Add(tgtIn);
        simIn.AddEwSuite(new ElectronicWarfareSuite { Aircraft = tgtIn });

        simIn.Sensors.UpdateContacts();
        simIn.GetEwSuite(tgtIn.Id)!.Update(simIn); // the pilot's intent -> jammer transmits
        simIn.Sensors.UpdateContacts();
        Assert.Contains(obsIn.OwnContacts, c => c.TargetId == tgtIn.Id);

        // Outside the predicted radius: the jamming wins, the target is lost.
        var simOut = NewSim();
        var obsOut = NewAircraft(simOut, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var tgtOut = NewAircraft(simOut, Faction.Red, new Vec3(rbt * 1.2, 0, 8_000),
            model: ConvModel(jammerRange: 60_000, jammerPower: power));
        tgtOut.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        simOut.Aircraft.Add(obsOut); simOut.Aircraft.Add(tgtOut);
        simOut.AddEwSuite(new ElectronicWarfareSuite { Aircraft = tgtOut });

        simOut.Sensors.UpdateContacts();
        simOut.GetEwSuite(tgtOut.Id)!.Update(simOut); // the pilot's intent -> jammer transmits
        simOut.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsOut.OwnContacts, c => c.TargetId == tgtOut.Id);
    }

    [Fact]
    public void Jammed_Track_Quality_Falls_With_The_Jammer_Load()
    {
        // At 30 km a standard 3 kW jammer imposes a load of 3 on an air radar, so the
        // quality factor is 1/√4 = 0.5 - the same magnitude as the pre-T3.2 flat factor,
        // applied at the contact's range instead of everywhere. The base quality term is
        // normalized by the radar's *effective* range against the target (the burn-
        // through radius once jamming), so a target near the edge of what is visible
        // starts from the low end of the quality ramp.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(30_000, 0, 8_000), model: ConvModel(jammerRange: 45_000));
        target.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        var skill = 0.85 + 0.3 * 0.5; // the default-skill factor (1.0)
        var qf = JammingPhysics.QualityFactor(30_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        // C7: the scan ripple rides the quality - both UpdateContacts calls below run at
        // the same sim time, so the same factor (the public helper, at the observer's own
        // id and the target's azimuth) divides out of both, isolating the jamming effect.
        var scan = RadarPhysics.ScanFactor(sim.Time, observer.Id, Vec3.HeadingOf(target.Pos - observer.Pos));

        sim.Sensors.UpdateContacts(); // jammer still dark (effective range = 45 km)
        var unjammed = observer.OwnContacts.Single(c => c.TargetId == target.Id).Quality;
        Assert.Equal((0.6 + 0.4 * (1 - 30_000.0 / 45_000.0)) * skill * scan, unjammed, 6);

        sim.GetEwSuite(target.Id)!.Update(sim); // the pilot's intent -> jammer transmits
        sim.Sensors.UpdateContacts();
        var jammed = observer.OwnContacts.Single(c => c.TargetId == target.Id).Quality;
        var rbt = JammingPhysics.BurnThroughRange(45_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        var expected = (0.6 + 0.4 * (1 - 30_000.0 / rbt)) * qf * skill * scan;
        Assert.Equal(expected, jammed, 6);
        Assert.True(jammed < unjammed, "the jammed track must be of lower quality");
    }

    [Fact]
    public void A_Ground_Radar_Loses_A_Jamming_Target_Sooner_Than_An_Air_Radar()
    {
        // A ground radar is twice as jamming-sensitive (a large dish gathers more of the
        // noise), so the same standard jammer burns through it closer in: against an
        // 80 km ground radar the burn-through radius is ~ 65 km, and a target at 70 km
        // - inside the unjammed range - drops out once it jams. (The target flies east,
        // so its radial velocity is well outside the Doppler notch and the loss is the
        // burn-through alone, not the clutter/MTI processing.)
        double RunGround(bool jamming)
        {
            var sim = NewSim();
            var a = NewAircraft(sim, Faction.Red, new Vec3(70_000, 0, 8_000),
                model: jamming ? ConvModel(jammerRange: 80_000) : ConvModel(),
                heading: Math.PI / 2);
            if (jamming) a.JammerOn = true; // the pilot's intent: the jammer is scheduled on
            sim.Aircraft.Add(a);
            if (jamming) sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
            var radar = new GroundRadar(sim.NextId())
            {
                Name = "Ground Radar",
                Faction = Faction.Blue,
                Position = new Vec3(0, 0, 0),
                Range = 80_000,
                Height = 100,
            };
            sim.AddGroundUnit(radar);

            sim.GroundSensors.Update(); // jammer still dark
            if (jamming) sim.GetEwSuite(a.Id)!.Update(sim); // the pilot's intent -> jammer transmits
            sim.GroundSensors.Update();
            return radar.Contacts.Count(c => c.TargetId == a.Id);
        }

        Assert.True(RunGround(jamming: false) == 1, "the unjammed target at 70 km is inside the 80 km range");
        Assert.True(RunGround(jamming: true) == 0, "the jamming target at 70 km is outside the ≈ 65 km burn-through radius");
    }

    [Fact]
    public void A_Target_Outside_The_Jammer_Envelope_Is_Not_Jammed()
    {
        // The jammer only transmits inside its envelope: a target beyond it degrades the
        // radar's picture no more than a silent one, even though its EW suite is jamming
        // (the RWR is lit - the jammer is on, just out of reach at this range).
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 60_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(50_000, 0, 8_000), model: ConvModel(jammerRange: 40_000));
        target.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        var baseQ = 0.6 + 0.4 * (1 - 50_000.0 / 60_000.0);
        var skill = 0.85 + 0.3 * 0.5;
        var scan = RadarPhysics.ScanFactor(sim.Time, observer.Id, Vec3.HeadingOf(target.Pos - observer.Pos)); // C7: divide the ripple out

        sim.Sensors.UpdateContacts(); // jammer still dark
        var before = observer.OwnContacts.Single(c => c.TargetId == target.Id).Quality;
        Assert.Equal(baseQ * skill * scan, before, 6);

        sim.GetEwSuite(target.Id)!.Update(sim);
        Assert.True(sim.GetEwSuite(target.Id)!.Jamming, "the pilot's intent is on, so the suite is jamming");
        sim.Sensors.UpdateContacts();
        var after = observer.OwnContacts.Single(c => c.TargetId == target.Id).Quality;
        Assert.Equal(before, after, 6); // 50 km >= 40 km envelope -> no jamming at this range
    }

    // --- Jammer scheduling (T3.2(b)): the pilot drives the jammer -------------------
    // The pilot turns the jammer on while a radar threat is present (an RWR alert, a
    // ground-RWR alert, or an inbound missile) and keeps it on for a quiet window after
    // the last warning, then goes dark. The EW suite applies the emission discipline on
    // top. These tests run real ticks, so the full pipeline is exercised: sensors -> RWR
    // picture -> EW suite -> pilot.

    /// <summary>
    /// A red jet (<paramref name="model"/>, a pilot, and an EW suite) 50 km from a blue
    /// radar observer whose 80 km radar tracks it. The jet's own 45 km radar cannot see
    /// the observer, so the pilot never engages it - the test is about the jammer only.
    /// The 80x80 km arena keeps both aircraft inside the map boundary for the whole run.
    /// </summary>
    private static (BattleSimulation sim, Aircraft a, Aircraft observer, Pilot pilot) JammingSquad(AircraftModel model)
    {
        var sim = NewSim(width: 80_000, depth: 80_000);
        var a = NewAircraft(sim, Faction.Red, new Vec3(50_000, 0, 8_000), model: model);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 80_000));
        sim.Aircraft.Add(a); sim.Aircraft.Add(observer);
        var sq = new Squadron { Name = "Test", Faction = Faction.Red };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
        return (sim, a, observer, pilot);
    }

    [Fact]
    public void A_Jet_With_No_Radar_Threat_Keeps_Its_Jammer_Dark()
    {
        // No enemy radar tracks the jet and no missile is inbound: the pilot keeps the
        // jammer dark (a jammer that transmitted for the whole battle would be a
        // permanent emission with no threat to justify it).
        var (sim, a, observer, pilot) = JammingSquad(ConvModel(jammerRange: 35_000));
        observer.RadarOn = false; // the observer does not look - no threat for our jet

        for (var i = 0; i < 20; i++) sim.Tick(0.1);

        Assert.False(a.JammerOn, "no radar threat → the pilot keeps the jammer dark");
        Assert.False(sim.GetEwSuite(a.Id)!.Jamming);
    }

    [Fact]
    public void A_Jet_Turns_Its_Jammer_On_When_A_Radar_Tracks_It()
    {
        // The enemy radar has a track on the jet (RWR alert): the pilot schedules the
        // jammer on, and the suite transmits the intent.
        var (sim, a, observer, pilot) = JammingSquad(ConvModel(jammerRange: 35_000));

        for (var i = 0; i < 10; i++) sim.Tick(0.1);

        var ew = sim.GetEwSuite(a.Id)!;
        Assert.True(ew.RwrAlert, "the enemy radar tracks the jet");
        Assert.True(a.JammerOn, "the pilot turns the jammer on while tracked");
        Assert.True(ew.Jamming, "the suite transmits the pilot's intent");
    }

    [Fact]
    public void The_Jammer_Holds_For_A_Quiet_Window_After_The_Last_Alert()
    {
        // The enemy radar tracks the jet, then goes dark (the observer is pilotless, so
        // nothing re-arms it). The jet's RWR picture coasts the last track for 3 s
        // (X11), so the alert persists through the coast; the pilot's quiet window then
        // keeps the jammer on for 5 s after the alert finally drops. In total the jammer
        // stays on ~8 s after the last real fix - long enough that the enemy radar
        // cannot re-acquire the jet in the coast gap (the pre-T3.2(b) jammer blinked off
        // with the alert and gave the enemy a free unjammed fix every ~3 s).
        var (sim, a, observer, pilot) = JammingSquad(ConvModel(jammerRange: 35_000));

        for (var i = 0; i < 20; i++) sim.Tick(0.1); // 2 s of being tracked
        Assert.True(a.JammerOn, "the jet jams while tracked");

        observer.RadarOn = false; // the enemy radar goes dark (t = 2 s)

        // 4 s later: the 3 s coast has expired (the alert dropped) but the quiet window
        // is still running - the jammer stays on.
        for (var i = 0; i < 40; i++) sim.Tick(0.1);
        var ew = sim.GetEwSuite(a.Id)!;
        Assert.False(ew.RwrAlert, "the coasted track is gone after 3 s");
        Assert.True(a.JammerOn, "the quiet window keeps the jammer on after the last alert");

        // 12 s later: coast (3 s) + window (5 s) have both expired - the jet is quiet.
        for (var i = 0; i < 80; i++) sim.Tick(0.1);
        Assert.False(a.JammerOn, "the quiet window has expired — the jammer goes dark");
        Assert.False(ew.Jamming);
    }

    [Fact]
    public void A_Silent_Stealth_Jet_Keeps_Its_Jammer_Dark_Until_A_Missile_Is_Inbound()
    {
        // The full pipeline with a real pilot: a silent stealth jet (radar off) is
        // tracked by a ground radar. The pilot schedules the jammer (a radar threat is
        // present), but the suite's emission discipline keeps it dark - a silent jet
        // does not switch on a louder transmitter than the radar. When a missile is
        // inbound, self-protection beats stealth: the same intent now transmits.
        var sim = NewSim(width: 80_000, depth: 80_000);
        var a = NewAircraft(sim, Faction.Red, new Vec3(50_000, 0, 8_000),
            model: ConvModel(jammerRange: 35_000, stealth: true));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Red };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "Ground Radar", Faction = Faction.Blue,
            Position = new Vec3(0, 0, 0), Range = 80_000, Height = 100,
        };
        sim.AddGroundUnit(radar);
        // One-sided battle (air vs. ground defense): Blue has no aircraft, so record the
        // starting strength or the L5 rule would end the battle on tick one.
        sim.RecordStartingAircraft();

        for (var i = 0; i < 20; i++) sim.Tick(0.1);
        Assert.True(ew.GroundRwrAlert, "the ground radar tracks the jet");
        Assert.True(a.JammerOn, "the pilot schedules the jammer (a radar threat is present)");
        Assert.False(ew.Jamming, "emission discipline: a silent stealth jet keeps its jammer dark");

        // A radar-guided missile inbound on the silent jet, 1.5 km behind it (inside the
        // MAW range, outside the 1 km countermeasure burst shell) - seeker active (N5:
        // the MAW cues a seeker-active missile only). Placed relative to the
        // jet's current position so it stays inside the battle area.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Sarh,
            LauncherId = radar.Id,
            Faction = Faction.Blue,
            TargetId = a.Id,
            Pos = new Vec3(a.Pos.X - 1_500, a.Pos.Y, a.Pos.Z),
            Vel = new Vec3(100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        sim.Tick(0.1);
        Assert.True(ew.InboundMissile != null, "the MAW sees the inbound missile");
        Assert.True(ew.Jamming, "self-protection beats stealth: the silent jet jams when attacked");
    }

    [Fact]
    public void An_Airframe_Without_A_Jammer_Never_Jams()
    {
        // A jet without a jammer has nothing to schedule: the pilot keeps JammerOn dark
        // even while tracked, and the suite has no jammer to run.
        var (sim, a, observer, pilot) = JammingSquad(ConvModel()); // no jammer fitted

        for (var i = 0; i < 10; i++) sim.Tick(0.1);

        var ew = sim.GetEwSuite(a.Id)!;
        Assert.True(ew.RwrAlert, "the enemy radar tracks the jet");
        Assert.False(a.JammerOn, "no jammer fitted → nothing to schedule");
        Assert.False(ew.Jamming);
    }

    [Fact]
    public void A_Destroyed_Jet_Stops_Jamming()
    {
        // A destroyed (or landed) jet stops transmitting: the pilot darks the radar and
        // the jammer together - a wreck does not keep an emitter hot.
        var (sim, a, observer, pilot) = JammingSquad(ConvModel(jammerRange: 35_000));

        for (var i = 0; i < 10; i++) sim.Tick(0.1);
        Assert.True(a.JammerOn, "the jet is jamming while tracked");

        a.Alive = false; // destroyed
        pilot.Update(sim, 0.1);
        sim.GetEwSuite(a.Id)!.Update(sim);

        Assert.False(a.JammerOn, "a destroyed jet stops jamming");
        Assert.False(a.RadarOn, "a destroyed jet stops transmitting (as before)");
        Assert.False(sim.GetEwSuite(a.Id)!.Jamming, "the suite stops jamming with the jet");
    }
}

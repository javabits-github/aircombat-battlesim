using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the air sensor system, the tactical data link, and the honest-sensing
/// headline: a pilot only ever sees what its sensors report. These pin the detection
/// rules (range, stealth, jamming, weather, terrain line-of-sight), the no-god-view
/// guarantee (contacts are noisy estimates, not truth), and the data-link sharing.
/// </summary>
public class SensorSystemTests
{
    // --- Range gating ------------------------------------------------------------

    [Fact]
    public void Target_In_Range_Is_Detected()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Target_Out_Of_Range_Is_Not_Detected()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(30_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    // --- Stealth -----------------------------------------------------------------

    [Fact]
    public void Stealth_Target_Is_Detected_At_Shorter_Range()
    {
        // A conventional target at 25 km is inside the 45 km radar range; a stealth
        // target (RCS 0.05) at the same range is outside the shrunken range
        // (45 km x 0.05^0.25 ~ 21 km) and is not detected.
        var (simC, obsC, tgtC) = PairAt(25_000, targetRcs: 1.0);
        simC.Sensors.UpdateContacts();
        Assert.Contains(obsC.OwnContacts, c => c.TargetId == tgtC.Id);

        var (simS, obsS, tgtS) = PairAt(25_000, targetRcs: 0.05);
        simS.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsS.OwnContacts, c => c.TargetId == tgtS.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft target) PairAt(double dist, double targetRcs)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(dist, 0, 8_000), model: ConvModel(rcs: targetRcs));
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    // --- Aspect-dependent RCS (T2.3) ----------------------------------------------

    /// <summary>
    /// A stealth airframe with published-style aspect values (F-35C-ish): a ~30x RCS
    /// contrast nose-on vs broadside, which the 1/4-power law turns into a 1.78x range
    /// contrast.
    /// </summary>
    private static AircraftModel StealthModel() => new()
    {
        Name = "Stealth", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, Tsfc = 0.4288, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 0.03, RcsFront = 0.0025, RcsSide = 0.075, RcsRear = 0.025,
    };

    [Fact]
    public void Stealth_Front_Aspect_Is_Detected_Later_Than_Side_Aspect()
    {
        // The target sits 15 km east of the observer - between the two shrunken ranges:
        //   broadside: 45 km x 0.075^0.25  ~ 23.5 km  -> detected
        //   nose-on:   45 km x 0.0025^0.25 ~ 10.1 km  -> not detected
        // (Visual is 6 km and the IR lock 4 km, so only the radar can reach it.)
        var (simFront, obsFront, tgtFront) = AspectPair(targetHeading: -Math.PI / 2); // nose-on
        simFront.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsFront.OwnContacts, c => c.TargetId == tgtFront.Id);

        var (simSide, obsSide, tgtSide) = AspectPair(targetHeading: 0); // broadside
        simSide.Sensors.UpdateContacts();
        Assert.Contains(obsSide.OwnContacts, c => c.TargetId == tgtSide.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft target) AspectPair(double targetHeading)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), model: StealthModel(), heading: targetHeading);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    // --- Doppler notch + low-altitude clutter (T2.3) ------------------------------

    /// <summary>
    /// Observer at the origin, target at (x, 0, z) with the given heading, conventional
    /// airframe, 45 km radar. (The target is ~15.1 km away at x = 15 km / z = 6 km.)
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft target) NotchPair(double targetX, double targetZ, double targetHeading)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(targetX, 0, targetZ), model: ConvModel(), heading: targetHeading);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    [Fact]
    public void A_Notched_Target_Escapes_A_Look_Down_Radar()
    {
        // The target sits 2 km below the observer (look-down) and flies due north, so its
        // motion is purely tangential to the line of sight: radial velocity 0, inside the
        // +/-30 m/s notch. The clutter/MTI processing cuts the radar range to a quarter
        // (45 km -> 11.25 km), and the target at 15.1 km is outside that - it escapes.
        // (Visual is 6 km and the IR lock 4 km, so nothing else can reach it.)
        var (sim, obs, tgt) = NotchPair(15_000, 6_000, targetHeading: 0); // crossing
        sim.Sensors.UpdateContacts();
        Assert.DoesNotContain(obs.OwnContacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void A_Hot_Target_Is_Seen_By_The_Same_Look_Down_Radar()
    {
        // Same geometry, but the target flies east - directly away from the observer - so
        // its radial velocity is ~300 m/s, far outside the notch. The full 45 km range
        // applies and the target at 15.1 km is seen: same RCS, same range, opposite fate
        // (the roadmap's "notched target escapes where a hot target is seen").
        var (sim, obs, tgt) = NotchPair(15_000, 6_000, targetHeading: Math.PI / 2); // opening
        sim.Sensors.UpdateContacts();
        Assert.Contains(obs.OwnContacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void A_Crossing_Target_At_The_Same_Altitude_Is_Not_Notched()
    {
        // The notch is look-down-gated: at the observer's own altitude the beam is
        // horizontal, out of the ground-clutter region, so a crossing (radial 0) target
        // is still detected at the full range.
        var (sim, obs, tgt) = NotchPair(15_000, 8_000, targetHeading: 0); // crossing, level
        sim.Sensors.UpdateContacts();
        Assert.Contains(obs.OwnContacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void Low_Altitude_Clutter_Shrinks_Air_Radar_Range()
    {
        // Both targets fly east (hot - no notch), 30 km out; only their AGL differs. The
        // high target (8 km AGL) is in a clutter-free beam and is seen; the low target
        // (100 m AGL) sits in the ground clutter, which cuts the range to
        // 45 km x 0.575 ~ 25.9 km - and at 31 km slant it escapes.
        var (simHigh, obsHigh, tgtHigh) = NotchPair(30_000, 8_000, targetHeading: Math.PI / 2);
        simHigh.Sensors.UpdateContacts();
        Assert.Contains(obsHigh.OwnContacts, c => c.TargetId == tgtHigh.Id);

        var (simLow, obsLow, tgtLow) = NotchPair(30_000, 100, targetHeading: Math.PI / 2);
        simLow.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsLow.OwnContacts, c => c.TargetId == tgtLow.Id);
    }

    // --- Radar horizon (H1) ---------------------------------------------------------

    /// <summary>
    /// Observer and target fly east along the X axis (hot - no notch) at the given
    /// altitudes, <paramref name="targetX"/> meters apart horizontally, on a map wide
    /// enough to hold the pair. The observer carries the given radar range; both are
    /// conventional airframes in clear weather.
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft target) HorizonPair(
        double targetX, double observerZ, double targetZ, double radarRange)
    {
        var sim = NewSim(width: targetX + 40_000);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, observerZ), model: ConvModel(radarRange: radarRange));
        var target = NewAircraft(sim, Faction.Red, new Vec3(targetX, 0, targetZ), model: ConvModel(), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    [Fact]
    public void A_Low_Target_Beyond_The_Radar_Horizon_Drops_Out()
    {
        // Both jets at 100 m, 100 km apart: the mutual horizon is 4124*(10+10) ~ 82.5 km,
        // so the curvature bulge hides the target - even though the 200 km radar, shrunk
        // only by the ~0.575 ground-clutter factor at 100 m AGL, still reaches ~115 km
        // (beyond the 100 km slant). Range alone would detect it; the horizon does not.
        var (sim, obs, tgt) = HorizonPair(100_000, observerZ: 100, targetZ: 100, radarRange: 200_000);
        sim.Sensors.UpdateContacts();
        Assert.DoesNotContain(obs.OwnContacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void The_Same_Target_Re_Appears_When_It_Climbs_Above_The_Horizon()
    {
        // The same pair with the target climbed to 5 km: the horizon grows to
        // 4124*(10+70.7) ~ 333 km and the clutter factor to ~ 1, so the radar sees it at
        // the full 200 km - the drop-out above was the horizon, not the range.
        var (sim, obs, tgt) = HorizonPair(100_000, observerZ: 100, targetZ: 5_000, radarRange: 200_000);
        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(obs.OwnContacts, c => c.TargetId == tgt.Id);
        Assert.Equal(SensorType.Radar, contact.Source);
    }

    [Fact]
    public void At_Cruise_Altitude_The_Horizon_Does_Not_Bind()
    {
        // Two jets at 8 km, 100 km apart: the horizon is 4124*(89.4+89.4) ~ 738 km -
        // far beyond any radar range - so a flat-map engagement at cruise altitude is
        // unchanged by H1: the horizon only binds where it actually binds.
        var (sim, obs, tgt) = HorizonPair(100_000, observerZ: 8_000, targetZ: 8_000, radarRange: 200_000);
        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(obs.OwnContacts, c => c.TargetId == tgt.Id);
        Assert.Equal(SensorType.Radar, contact.Source);
    }

    // --- IRST (T2.4) ---------------------------------------------------------------

    /// <summary>
    /// Observer at the origin with no radar (radarRange 0) and the given IRST range;
    /// target 15 km east at 8 km altitude, flying east (directly away -> rear aspect,
    /// the hottest infrared signature). With the radar removed from the picture, only
    /// the IRST (and the 6 km visual / ~4 km IR lock) can reach it.
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft target) IrstPair(
        double irstRange, Weather? weather = null)
    {
        var sim = NewSim(weather: weather);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: irstRange));
        var target = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), model: ConvModel(), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    [Fact]
    public void Irst_Sees_A_Target_That_Radar_Cannot()
    {
        // An observer with no radar at all still sees a target at 15 km through its
        // 18 km IRST (rear aspect, high altitude: ~ 17.5 km effective) - the passive
        // sensor works on its own.
        var (sim, obs, tgt) = IrstPair(18_000);
        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(obs.OwnContacts, c => c.TargetId == tgt.Id);
        Assert.Equal(SensorType.InfraredSearch, contact.Source);
    }

    [Fact]
    public void Irst_Sees_Stealth_And_Conventional_Targets_Equally()
    {
        // Two targets at the same geometry: one conventional (RCS 1.0), one stealth
        // (RCS 0.01). The observer's 20 km radar sees only the conventional one (the
        // stealth RCS shrinks it to 20 km x 0.01^0.25 ~ 6.3 km); the IRST sees both -
        // it measures heat, not radar cross-section, so stealth is invisible to it.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000, irstRange: 18_000));
        var conv = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), model: ConvModel(rcs: 1.0), heading: Math.PI / 2);
        var stealth = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), model: ConvModel(rcs: 0.01), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(conv); sim.Aircraft.Add(stealth);

        sim.Sensors.UpdateContacts();

        var convContact = Assert.Single(observer.OwnContacts, c => c.TargetId == conv.Id);
        Assert.Equal(SensorType.Radar, convContact.Source); // radar beats the IRST on quality
        var stealthContact = Assert.Single(observer.OwnContacts, c => c.TargetId == stealth.Id);
        Assert.Equal(SensorType.InfraredSearch, stealthContact.Source); // only the IRST reaches it
    }

    [Fact]
    public void Irst_Sees_The_Rear_Of_A_Target_But_Not_Its_Front()
    {
        // The target sits 12 km east of the observer (visual is 6 km, so only the IRST
        // is in play). Flying east - directly away - it presents its exhaust plume:
        // 18 km x 1.0 (rear) ~ 17.5 km -> seen. Flying west - directly toward the
        // observer - it presents its nose: 18 km x 0.4 (front) ~ 7 km -> not seen.
        // Same airframe, same range, opposite fate (the roadmap's "rear is hot").
        var simRear = NewSim();
        var obsRear = NewAircraft(simRear, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: 18_000));
        var tgtRear = NewAircraft(simRear, Faction.Red, new Vec3(12_000, 0, 8_000), model: ConvModel(), heading: Math.PI / 2); // away
        simRear.Aircraft.Add(obsRear); simRear.Aircraft.Add(tgtRear);
        simRear.Sensors.UpdateContacts();
        Assert.Contains(obsRear.OwnContacts, c => c.TargetId == tgtRear.Id);

        var simFront = NewSim();
        var obsFront = NewAircraft(simFront, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: 18_000));
        var tgtFront = NewAircraft(simFront, Faction.Red, new Vec3(12_000, 0, 8_000), model: ConvModel(), heading: -Math.PI / 2); // toward
        simFront.Aircraft.Add(obsFront); simFront.Aircraft.Add(tgtFront);
        simFront.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsFront.OwnContacts, c => c.TargetId == tgtFront.Id);
    }

    [Fact]
    public void Clouds_And_Rain_Shrink_The_IRST_Range()
    {
        // The target sits 15 km out: inside the 18 km IRST range in clear air, but a
        // storm (IrFactor 1 - 0.5*1.0 - 0.4*0.85 = 0.16 -> ~ 2.8 km effective) hides it.
        var (simClear, obsClear, tgtClear) = IrstPair(18_000, weather: Weather.Clear());
        simClear.Sensors.UpdateContacts();
        Assert.Contains(obsClear.OwnContacts, c => c.TargetId == tgtClear.Id);

        var (simStorm, obsStorm, tgtStorm) = IrstPair(18_000, weather: Weather.Storm());
        simStorm.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsStorm.OwnContacts, c => c.TargetId == tgtStorm.Id);
    }

    [Fact]
    public void A_Near_Ground_Target_Is_Harder_For_IRST_To_See()
    {
        // Both targets sit 15 km east, flying east (rear aspect, hottest), at the same
        // range - only their altitude differs. The high one (8 km AGL) is against the
        // clean cold sky (x 0.97); the low one (100 m AGL) blends into the warm ground
        // background (x 0.61): 18 km x 0.61 ~ 11 km < 15 km, so it escapes.
        var simHigh = NewSim();
        var obsHigh = NewAircraft(simHigh, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: 18_000));
        var tgtHigh = NewAircraft(simHigh, Faction.Red, new Vec3(15_000, 0, 8_000), model: ConvModel(), heading: Math.PI / 2);
        simHigh.Aircraft.Add(obsHigh); simHigh.Aircraft.Add(tgtHigh);
        simHigh.Sensors.UpdateContacts();
        Assert.Contains(obsHigh.OwnContacts, c => c.TargetId == tgtHigh.Id);

        var simLow = NewSim();
        var obsLow = NewAircraft(simLow, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: 18_000));
        var tgtLow = NewAircraft(simLow, Faction.Red, new Vec3(15_000, 0, 100), model: ConvModel(), heading: Math.PI / 2);
        simLow.Aircraft.Add(obsLow); simLow.Aircraft.Add(tgtLow);
        simLow.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsLow.OwnContacts, c => c.TargetId == tgtLow.Id);
    }

    [Fact]
    public void A_Radar_Contact_Wins_The_Per_Target_Best_Where_Both_Reach()
    {
        // The target sits 10 km out, inside both the 20 km radar and the 18 km IRST.
        // The radar fix is higher-quality (0.6-1.0 vs 0.5-0.8), so the picture carries
        // the radar contact, not the IRST one - IRST fills the gaps, it does not
        // displace the primary sensor.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000, irstRange: 18_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel(), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(observer.OwnContacts, c => c.TargetId == target.Id);
        Assert.Equal(SensorType.Radar, contact.Source);
    }

    [Fact]
    public void An_Irst_Contact_Is_A_Noisy_Estimate_Not_The_Truth()
    {
        // The IRST is a sensor like any other: it reports an estimate with error, never
        // the truth (no god-view), and its error is bounded by the range-scaled bound.
        var (sim, obs, tgt) = IrstPair(18_000);
        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(obs.OwnContacts, c => c.TargetId == tgt.Id);

        var err = (contact.EstimatedPosition - tgt.Pos).Length;
        Assert.True(err > 0, "The estimate must not be the exact true position (no god-view)");
        Assert.True(err < 1_000, $"The estimate should be a bounded estimate of the truth, got {err:F0} m off");
    }

    [Fact]
    public void An_Irst_Detection_Does_Not_Appear_On_The_Targets_Rwr()
    {
        // The observer has no radar - only an IRST - so it detects the target purely
        // passively. A passive sensor emits nothing: the target's RWR must stay silent,
        // even though the IRST contact sits in the observer's picture. (This is what
        // makes a silent IRST intercept invisible to the target until it closes.)
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 0, irstRange: 18_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel(), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        var ew = new ElectronicWarfareSuite { Aircraft = target };
        sim.AddEwSuite(ew);

        sim.Sensors.UpdateContacts(); // the IRST detects the target (10 km < 18 km)
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);
        ew.Update(sim);               // rebuilds the RWR picture from the new sensor state

        Assert.False(ew.RwrAlert, "a passive IRST detection must not trip the target's RWR");
        Assert.Null(ew.RwrTrackerId);
    }

    [Fact]
    public void Terrain_Masks_The_IRST_Like_It_Masks_Radar()
    {
        // The 5000 m central plateau blocks the 2000 m line of sight between the pair,
        // so the IRST - a line-of-sight sensor - cannot see through it either.
        var sim = NewSim(terrain: MountainTerrain());
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 2_000), model: ConvModel(radarRange: 0, irstRange: 40_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(35_000, 20_000, 2_000), model: ConvModel(), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    // --- Emission control (T2.4b) --------------------------------------------------

    [Fact]
    public void A_Radar_Off_Aircraft_Makes_No_Radar_Fixes_And_Reports_Its_Radar_Off()
    {
        // The observer's 45 km radar reaches the target at 10 km, but with the radar
        // switched off (a silent stealth jet) it makes no radar fixes at all and reports
        // itself as off; switching it back on restores the track (and the Track state).
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000, stealth: true));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        observer.RadarOn = false;
        sim.Sensors.UpdateContacts();
        Assert.Empty(observer.OwnContacts); // 10 km is beyond visual (6 km) and IRST (none) too
        Assert.Equal(RadarState.Off, observer.RadarState);

        observer.RadarOn = true;
        sim.Sensors.UpdateContacts();
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id && c.Source == SensorType.Radar);
        Assert.Equal(RadarState.Track, observer.RadarState);
    }

    [Fact]
    public void A_Radar_Off_Aircraft_Still_Sees_Through_Visual_And_IRST()
    {
        // Turning the radar off silences only the radar: the passive sensors keep working,
        // so a silent stealth jet is blind at long range but not at close range.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000, irstRange: 18_000, stealth: true));
        var near = NewAircraft(sim, Faction.Red, new Vec3(4_000, 0, 8_000), heading: Math.PI / 2);   // 4 km: inside the 6 km visual
        var far = NewAircraft(sim, Faction.Red, new Vec3(12_000, 0, 8_000), heading: Math.PI / 2); // 12 km: only the IRST reaches it
        sim.Aircraft.Add(observer); sim.Aircraft.Add(near); sim.Aircraft.Add(far);

        observer.RadarOn = false;
        sim.Sensors.UpdateContacts();

        // Both targets fly directly away (rear aspect, the hottest infrared signature),
        // so the 18 km IRST reaches both; at 4 km the sharp visual fix wins the per-target
        // best, at 12 km only the IRST is in play.
        var nearContact = Assert.Single(observer.OwnContacts, c => c.TargetId == near.Id);
        Assert.Equal(SensorType.Visual, nearContact.Source);
        var farContact = Assert.Single(observer.OwnContacts, c => c.TargetId == far.Id);
        Assert.Equal(SensorType.InfraredSearch, farContact.Source);
    }

    [Fact]
    public void A_Silent_Aircraft_Does_Not_Appear_On_The_Targets_Rwr()
    {
        // The roadmap's headline: a stealth jet with its radar off is absent from the
        // enemy's RWR (a radar that is off emits nothing); the moment it turns the radar
        // on, the RWR alerts.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 200_000, stealth: true));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        var ew = new ElectronicWarfareSuite { Aircraft = target };
        sim.AddEwSuite(ew);

        observer.RadarOn = false; // silent running
        sim.Sensors.UpdateContacts();
        ew.Update(sim);
        Assert.False(ew.RwrAlert, "a silent (radar-off) aircraft must not appear on the target's RWR");

        observer.RadarOn = true;
        sim.Sensors.UpdateContacts();
        ew.Update(sim);
        Assert.True(ew.RwrAlert, "switching the radar on must alert the target's RWR");
        Assert.Equal(observer.Id, ew.RwrTrackerId);
    }

    [Fact]
    public void Coasted_Contacts_Drop_From_The_Rwr_When_The_Radar_Goes_Off()
    {
        // A track last updated by the radar coasts (labelled Source = Radar) for up to
        // 3 s after the radar switches off. The RWR picture must skip a radar-off
        // airframe entirely, so the target's RWR goes quiet immediately - not after the
        // coast window expires.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000, stealth: true));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        var ew = new ElectronicWarfareSuite { Aircraft = target };
        sim.AddEwSuite(ew);

        // The radar is on: the target's RWR alerts. (Full ticks, so the sim clock
        // advances and the coast window below can elapse.)
        sim.Tick(0.1);
        Assert.True(ew.RwrAlert, "Expected the RWR to alert while the enemy radar tracks");

        // The observer goes silent. Its track on the target now coasts (the target is
        // outside visual / IR / IRST range), still labelled Source = Radar...
        observer.RadarOn = false;
        sim.Tick(0.1);
        var coasted = Assert.Single(observer.OwnContacts, c => c.TargetId == target.Id);
        Assert.True(coasted.IsCoasted);
        Assert.Equal(SensorType.Radar, coasted.Source);
        // ...but the RWR picture skips the silent airframe, so the alert drops at once.
        Assert.False(ew.RwrAlert, "a coasted (predicted) contact must not keep the RWR alerting once the radar is off");
    }

    // --- No god-view -------------------------------------------------------------

    [Fact]
    public void Contact_Position_Is_A_Noisy_Estimate_Not_The_Truth()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(observer.OwnContacts, c => c.TargetId == target.Id);

        var err = (contact.EstimatedPosition - target.Pos).Length;
        Assert.True(err > 0, "The estimate must not be the exact true position (no god-view)");
        Assert.True(err < 500, $"The estimate should be a bounded estimate of the truth, got {err:F0} m off");
    }

    // --- Weather -----------------------------------------------------------------

    [Fact]
    public void Bad_Weather_Degrades_Detection_Range()
    {
        var (simClear, obsClear, tgtClear) = PairAt(10_000, weather: Weather.Clear());
        simClear.Sensors.UpdateContacts();
        Assert.Contains(obsClear.OwnContacts, c => c.TargetId == tgtClear.Id);

        var (simStorm, obsStorm, tgtStorm) = PairAt(10_000, weather: Weather.Storm());
        simStorm.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsStorm.OwnContacts, c => c.TargetId == tgtStorm.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft target) PairAt(double dist, Weather weather)
    {
        var sim = NewSim(weather: weather);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(dist, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    // --- Terrain line-of-sight ---------------------------------------------------

    /// <summary>A flat map with a tall central plateau (a "mountain"). Symmetric, so the
    /// heightmap x/y convention does not matter.</summary>
    private static ITerrain MountainTerrain()
    {
        const int n = 20;
        var heights = new double[n, n];
        for (var x = 0; x < n; x++)
            for (var y = 0; y < n; y++)
                heights[x, y] = (x >= 8 && x <= 11 && y >= 8 && y <= 11) ? 5_000 : 0;
        return new HeightmapTerrain(heights, 0, 0, 2_000); // 40 km map
    }

    [Fact]
    public void Terrain_Masks_Line_Of_Sight()
    {
        var sim = NewSim(terrain: MountainTerrain());
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 2_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(35_000, 20_000, 2_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        // The 5000 m central mountain is taller than the 2000 m line of sight, so it blocks.
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Clear_Terrain_Allows_Detection()
    {
        var sim = NewSim(); // flat terrain
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 2_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(35_000, 20_000, 2_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    // --- Data link ---------------------------------------------------------------

    [Fact]
    public void Data_Link_Shares_Allied_Contacts()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 10_000));
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(12_000, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(ally); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        sim.DataLink.Update();

        // The observer's own sensors do not reach the target (15 km > 10 km range)...
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
        // ...but the data link shares the ally's contact, so the observer's full picture has it.
        Assert.Contains(observer.Contacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Data_Link_Deduplicates_Contacts()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var ally1 = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var ally2 = NewAircraft(sim, Faction.Blue, new Vec3(8_000, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(ally1); sim.Aircraft.Add(ally2); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        sim.DataLink.Update();

        // Two allies both detect the target; the merged picture carries exactly one contact.
        Assert.Single(observer.Contacts, c => c.TargetId == target.Id);
    }

    // --- Jamming -----------------------------------------------------------------

    [Fact]
    public void Jamming_Degrades_Radar_Range()
    {
        // Control: a non-jamming target at 30 km is detected (30 < 45 km).
        var sim1 = NewSim();
        var obs1 = NewAircraft(sim1, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var tgt1 = NewAircraft(sim1, Faction.Red, new Vec3(30_000, 0, 8_000), model: ConvModel(jammerRange: 0));
        sim1.Aircraft.Add(obs1); sim1.Aircraft.Add(tgt1);
        sim1.Sensors.UpdateContacts();
        Assert.Contains(obs1.OwnContacts, c => c.TargetId == tgt1.Id);

        // A jamming target at 40 km: once its jammer is on, the standard 3 kW jammer
        // loads the radar and the effective range shrinks to the burn-through radius
        // (~ 33 km for this geometry - T3.2(a)), so the target at 40 km, inside the
        // unjammed 45 km range, drops out of the picture.
        var sim2 = NewSim();
        var obs2 = NewAircraft(sim2, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 45_000));
        var tgt2 = NewAircraft(sim2, Faction.Red, new Vec3(40_000, 0, 8_000), model: ConvModel(jammerRange: 45_000));
        tgt2.JammerOn = true; // the pilot's intent: the jammer is scheduled on
        sim2.Aircraft.Add(obs2); sim2.Aircraft.Add(tgt2);
        sim2.AddEwSuite(new ElectronicWarfareSuite { Aircraft = tgt2 });

        sim2.Sensors.UpdateContacts();              // observer detects the (not-yet-jamming) target
        sim2.GetEwSuite(tgt2.Id)!.Update(sim2);    // the pilot's intent -> jammer transmits
        sim2.Sensors.UpdateContacts();             // now jammed -> burn-through -> target lost
        Assert.DoesNotContain(obs2.OwnContacts, c => c.TargetId == tgt2.Id);
    }

    // --- Track persistence / coasting (X11) --------------------------------------

    [Fact]
    public void Masked_Target_Coasts_Then_Drops()
    {
        var sim = NewSim();
        // Both fly north at the same speed, so their east-west separation (and hence the
        // range) is stable: the target sits 10 km east, inside the 20 km radar range.
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        // Detect the target for a few ticks so its track has a velocity to coast on.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);

        // Mask the target: teleport it to 30 km east, outside the 20 km radar range.
        target.Pos = new Vec3(30_000, target.Pos.Y, 8_000);

        // Within the coast window the masked target still appears (coasted on its last
        // velocity) instead of flickering out of the picture.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.True(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A temporarily-masked target should coast in the contact list");

        // Past the coast window the stale track is dropped.
        for (var i = 0; i < 40; i++) sim.Tick(0.1);
        Assert.False(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A target masked past the coast window should be dropped");
    }

    [Fact]
    public void Destroyed_Target_Drops_Immediately_No_Ghost()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        // Build a track on the (live) target.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);

        // Kill the target. Its track must be dropped immediately - coasting a destroyed
        // target would leave a ghost contact the pilot could waste a missile on.
        target.Alive = false;
        sim.Tick(0.1);
        Assert.False(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A destroyed target's track should not coast as a ghost");
    }

    [Fact]
    public void Coasted_Contacts_Are_Emitted_In_Stable_TargetId_Order()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        // Three targets, all inside the 20 km radar range, with distinct sequential ids
        // (t1 < t2 < t3, in creation order).
        var t1 = NewAircraft(sim, Faction.Red, new Vec3(8_000, 0, 8_000));
        var t2 = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000));
        var t3 = NewAircraft(sim, Faction.Red, new Vec3(12_000, 0, 8_000));
        // Add them in a non-id order so the track dictionary's insertion (and, without the
        // fix, enumeration) order differs from the sorted order - this is what makes the
        // assertion below a real regression guard rather than a tautology.
        sim.Aircraft.Add(observer); sim.Aircraft.Add(t3); sim.Aircraft.Add(t1); sim.Aircraft.Add(t2);

        // Detect all three for a few ticks so each track has a velocity to coast on.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Equal(3, observer.OwnContacts.Count);

        // Mask all three (outside the 20 km radar range) so they coast.
        t1.Pos = new Vec3(30_000, 0, 8_000);
        t2.Pos = new Vec3(31_000, 0, 8_000);
        t3.Pos = new Vec3(32_000, 0, 8_000);
        sim.Tick(0.1);

        // The coasted contacts must be emitted in a stable, spec-defined order (ascending
        // target id), not the dictionary's slot order. This pins the Q1 determinism fix:
        // the picture is a pure function of the set of coasting targets.
        var ids = observer.OwnContacts.Select(c => c.TargetId).ToList();
        Assert.Equal(3, ids.Count);
        Assert.Equal(ids.OrderBy(i => i).ToList(), ids);
    }

    // --- Track-quality launch gate (T1.5, inverted per T3.1c) ---------------------
    // A coasted (predicted) or low-quality track is not launch-worthy; a fresh radar
    // contact is. Shot discipline scales with skill (T3.1c): a poor pilot fires on
    // whatever track it has, a top-skill pilot holds fire until the track is good.

    /// <summary>A synthetic contact with the given quality / source / coasted flag.</summary>
    private static Contact Track(double quality, SensorType source, bool coasted) => new()
    {
        TargetId = 1,
        EstimatedPosition = new Vec3(0, 5_000, 8_000),
        Range = 5_000,
        Quality = quality,
        Source = source,
        IsCoasted = coasted,
    };

    [Fact]
    public void A_Coasted_Track_Is_Never_Launch_Worthy()
    {
        // Even a high-quality coasted track is a pure prediction, not a fresh fix - the
        // coasted flag overrides the quality and the IR/visual exception.
        Assert.False(Track(0.9, SensorType.Radar, coasted: true).IsLaunchWorthy(0.45));
        Assert.False(Track(0.9, SensorType.Infrared, coasted: true).IsLaunchWorthy(0.45));
    }

    [Fact]
    public void A_Fresh_Radar_Track_Is_Launch_Worthy_Above_The_Bar_And_Not_Below()
    {
        Assert.True(Track(0.8, SensorType.Radar, coasted: false).IsLaunchWorthy(0.45));
        // A jammed / far radar track (quality 0.3) is below the 0.45 bar.
        Assert.False(Track(0.3, SensorType.Radar, coasted: false).IsLaunchWorthy(0.45));
    }

    [Fact]
    public void A_Fresh_Ir_Or_Visual_Lock_Is_Always_Launch_Worthy()
    {
        // IR and visual are short-range, high-confidence: a fresh lock is launch-worthy
        // regardless of the (radar) quality bar.
        Assert.True(Track(0.1, SensorType.Infrared, coasted: false).IsLaunchWorthy(0.45));
        Assert.True(Track(0.1, SensorType.Visual, coasted: false).IsLaunchWorthy(0.45));
    }

    [Fact]
    public void An_Irst_Track_Is_Never_Launch_Worthy()
    {
        // Even a fresh, high-quality IRST track is a passive awareness picture, not a
        // fire-control solution (it is coarse and RCS-independent) - the pilot uses it
        // to find and track a target, then launches on its radar/IR/visual fix.
        Assert.False(Track(0.8, SensorType.InfraredSearch, coasted: false).IsLaunchWorthy(0.35));
        Assert.False(Track(0.8, SensorType.InfraredSearch, coasted: true).IsLaunchWorthy(0.35));
    }

    [Fact]
    public void The_Quality_Threshold_Scales_With_Skill()
    {
        // Shot discipline scales with skill (T3.1c): a poor pilot fires on whatever track
        // it has, a top-skill pilot holds fire until the track is good.
        Assert.Equal(0.35, Contact.MinQualityForSkill(0.0), 3);
        Assert.Equal(0.45, Contact.MinQualityForSkill(0.5), 3);
        Assert.Equal(0.55, Contact.MinQualityForSkill(1.0), 3);
        // Monotonic: a higher-skill pilot has a higher (stricter) threshold.
        Assert.True(Contact.MinQualityForSkill(0.9) > Contact.MinQualityForSkill(0.1));
    }

    [Fact]
    public void A_Low_Skill_Pilot_Fires_On_A_Poor_Track_While_A_Top_Skill_Pilot_Holds()
    {
        // A jammed radar track of quality 0.4: below a top-skill pilot's bar (0.55) but
        // above a poor pilot's (0.35) - the poor pilot fires on it, the expert holds.
        var jammed = Track(0.4, SensorType.Radar, coasted: false);
        Assert.True(jammed.IsLaunchWorthy(Contact.MinQualityForSkill(0.0)),
            "a low-skill pilot should fire on a poor (jammed) track");
        Assert.False(jammed.IsLaunchWorthy(Contact.MinQualityForSkill(1.0)),
            "a top-skill pilot should hold fire until the track is good");
    }

    [Fact]
    public void A_Fire_And_Force_Arh_Launches_On_A_Fresh_Jammed_Track_Below_The_Bar()
    {
        // W2.1b: an ARH missile homes on its own seeker after launch - the launcher's
        // track only cues it and feeds midcourse updates. A jamming-degraded but fresh
        // (non-coasted) radar fix is launch-worthy for it even below the skill bar; the
        // same track is below the bar for a SARH, whose terminal homing rides the
        // launcher's illumination (a poor track predicts a poor shot).
        var jammed = Track(0.4, SensorType.Radar, coasted: false);
        Assert.True(jammed.IsLaunchWorthy(Contact.MinQualityForSkill(0.5), fireAndForget: true),
            "a fresh jammed radar fix cues a fire-and-forget ARH");
        Assert.False(jammed.IsLaunchWorthy(Contact.MinQualityForSkill(0.5), fireAndForget: false),
            "the same track is below the bar for a non-fire-and-forget weapon");
    }

    [Fact]
    public void Fire_And_Force_Never_Blesses_A_Coasted_Or_Irst_Track()
    {
        // The exemption relaxes the radar quality bar only. A coasted track is a pure
        // prediction, not a fix; an IRST picture is passive awareness, not a fire-control
        // solution - neither is launch-worthy for any weapon, fire-and-forget or not.
        Assert.False(Track(0.9, SensorType.Radar, coasted: true).IsLaunchWorthy(0.45, fireAndForget: true));
        Assert.False(Track(0.8, SensorType.InfraredSearch, coasted: false).IsLaunchWorthy(0.45, fireAndForget: true));
    }

    [Fact]
    public void Fire_And_Force_Keeps_The_Ir_Visual_And_Above_Bar_Exceptions()
    {
        // A fresh IR/visual lock stays launch-worthy for everything (the flag only ever
        // rides a radar missile), and an above-bar radar track is launch-worthy with or
        // without it - the exemption never lowers anything else.
        Assert.True(Track(0.1, SensorType.Infrared, coasted: false).IsLaunchWorthy(0.45, fireAndForget: true));
        Assert.True(Track(0.1, SensorType.Visual, coasted: false).IsLaunchWorthy(0.45, fireAndForget: true));
        Assert.True(Track(0.8, SensorType.Radar, coasted: false).IsLaunchWorthy(0.45, fireAndForget: true));
    }

    [Fact]
    public void Skill_Scales_The_Observers_Radar_Track_Quality()
    {
        // Two observers with the same radar at the same position see the same target: the
        // better pilot's track has higher quality (T3.1c - a better pilot works the radar
        // better). Same geometry, so only the skill differs.
        var sim = NewSim();
        var poor = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000), skill: 0.0);
        var expert = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000), skill: 1.0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), model: ConvModel());
        sim.Aircraft.Add(poor);
        sim.Aircraft.Add(expert);
        sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();

        var cPoor = poor.OwnContacts.Single(c => c.TargetId == target.Id);
        var cExpert = expert.OwnContacts.Single(c => c.TargetId == target.Id);
        // C7: the scan ripple is per-observer (each radar sweeps at its own phase), so two
        // observers at the same spot see the same target with different ripple factors -
        // divide the expert's factor out (the public helper, at the shared azimuth) to
        // isolate the skill effect the test is about.
        var az = Vec3.HeadingOf(target.Pos - poor.Pos);
        var scanRatio = RadarPhysics.ScanFactor(sim.Time, expert.Id, az) /
                        RadarPhysics.ScanFactor(sim.Time, poor.Id, az);
        Assert.True(cExpert.Quality / scanRatio > cPoor.Quality,
            $"the better pilot's track should be higher quality ({cExpert.Quality:F3} vs {cPoor.Quality:F3})");
    }
}

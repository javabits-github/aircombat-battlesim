using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the ground layer: the radar horizon (the key low-altitude-penetration
/// constraint - a ground radar cannot see a low target beyond ~4.124*(√h_1+√h_2) km),
/// honest ground detection (range, faction, horizon), and the SAM site's fire-control
/// loop (select a target from the shared picture, launch in envelope, respect ammo and
/// reload over time).
/// </summary>
public class GroundTests
{
    // --- Radar horizon -----------------------------------------------------------

    [Fact]
    public void Radar_Horizon_Grows_With_Sensor_And_Target_Height()
    {
        var low = GroundSensorSystem.RadarHorizon(100, 100);
        var highRadar = GroundSensorSystem.RadarHorizon(1000, 100);
        var highTarget = GroundSensorSystem.RadarHorizon(100, 1000);

        Assert.True(highRadar > low, "A higher radar sees a longer horizon");
        Assert.True(highTarget > low, "A higher-flying target is visible over a longer horizon");
    }

    [Fact]
    public void A_Target_Beyond_The_Radar_Horizon_Is_Not_Detected()
    {
        // A wide map so a target can sit beyond the horizon yet inside the nominal range.
        var sim = NewSim(width: 200_000);
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 200_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // Horizon for a 100 m radar and a 100 m target ~ 4124*(10+10) ~ 82 km.
        var near = NewAircraft(sim, Faction.Blue, new Vec3(50_000, 0, 100));  // 50 km, within horizon
        var far = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 0, 100)); // 100 km, beyond horizon
        sim.Aircraft.Add(near); sim.Aircraft.Add(far);

        sim.GroundSensors.Update();

        Assert.Contains(radar.Contacts, c => c.TargetId == near.Id);
        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == far.Id);
    }

    // --- Ground detection --------------------------------------------------------

    [Fact]
    public void A_Ground_Radar_Detects_An_Enemy_Aircraft_In_Range()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000)); // 20 km east
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        Assert.Contains(radar.Contacts, c => c.TargetId == a.Id);
    }

    [Fact]
    public void A_Ground_Radar_Ignores_Friendlies()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        var a = NewAircraft(sim, Faction.Red, new Vec3(20_000, 0, 8_000)); // same faction
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == a.Id);
    }

    [Fact]
    public void A_Ground_Radar_Reports_Only_The_Radial_Velocity_Component()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // An aircraft 20 km east and 8 km up, flying due north (Heading 0). Its true
        // velocity is 300 m/s, but the line of sight from the radar (20000, 0, 8000) has
        // no north component, so the motion is purely *tangential* - the radial (closing)
        // component is zero. A Doppler radar measures only the radial component, so the
        // reported velocity must be ~0, not the full 300 m/s (R5: the last true-state read
        // in the contact pipeline).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000));
        a.Heading = 0;   // due north
        a.Speed = 300;
        a.ClimbRate = 0;
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        var contact = radar.Contacts.Single(c => c.TargetId == a.Id);
        // Q3: the Doppler now carries +/-3 m/s of measurement noise, so the reported (radial)
        // velocity for purely tangential motion is 0 +/- 3 m/s - small, but not exactly zero.
        // The key R5 check is unchanged: it is a tiny fraction of the full 300 m/s speed (the
        // radial component, not the full velocity vector), so the bound sits just above the
        // noise floor and far below the true speed.
        Assert.True(contact.EstimatedVelocity.Length < 3.5,
            $"Expected the reported (radial) velocity to be within the ~3 m/s Doppler noise for tangential motion, got {contact.EstimatedVelocity.Length:F1} m/s (true speed {a.Speed} m/s)");
    }

    // --- Aspect-dependent RCS (T2.3) ----------------------------------------------

    [Fact]
    public void A_Ground_Radar_Sees_Stealth_From_The_Aspect_Not_The_Scalar()
    {
        // The radar sits due west of the target, so a target flying west (toward the
        // radar) presents its nose, and one flying north presents its side. At 20 km the
        // broadside range (80 km x 0.075^0.25 ~ 41.9 km) detects it, but the nose-on
        // range (80 km x 0.0025^0.25 ~ 17.9 km) does not.
        var (simFront, radarFront, tgtFront) = GroundAspectPair(targetHeading: -Math.PI / 2); // nose-on
        simFront.GroundSensors.Update();
        Assert.DoesNotContain(radarFront.Contacts, c => c.TargetId == tgtFront.Id);

        var (simSide, radarSide, tgtSide) = GroundAspectPair(targetHeading: 0); // broadside
        simSide.GroundSensors.Update();
        Assert.Contains(radarSide.Contacts, c => c.TargetId == tgtSide.Id);
    }

    private static (BattleSimulation sim, GroundRadar radar, Aircraft target) GroundAspectPair(double targetHeading)
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        var stealth = new AircraftModel
        {
            Name = "Stealth", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
            MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
            StallSpeed = 130, FuelCapacity = 3200, Tsfc = 0.4288, FuelReserve = 400,
            MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
            Rcs = 0.03, RcsFront = 0.0025, RcsSide = 0.075, RcsRear = 0.025,
        };
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000), model: stealth, heading: targetHeading);
        sim.Aircraft.Add(target);
        return (sim, radar, target);
    }

    // --- Doppler notch, AGL-scaled (T2.3) -----------------------------------------

    /// <summary>
    /// A ground radar at the origin (100 m high, 80 km range) and a conventional target
    /// at (x, 0, z) with the given heading. A wide map so the 60 km targets sit inside it.
    /// </summary>
    private static (BattleSimulation sim, GroundRadar radar, Aircraft target) GroundNotchPair(double targetX, double targetZ, double targetHeading)
    {
        var sim = NewSim(width: 200_000);
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        var target = NewAircraft(sim, Faction.Blue, new Vec3(targetX, 0, targetZ), heading: targetHeading);
        sim.Aircraft.Add(target);
        return (sim, radar, target);
    }

    [Fact]
    public void A_Notched_Low_Target_Escapes_A_Ground_Radar()
    {
        // The target flies 100 m above the ground, due north: its motion is purely
        // tangential to the line of sight (radial 0, inside the +/-30 m/s notch), and at
        // 100 m AGL the beam is full of ground clutter. The AGL-scaled notch cuts the
        // 80 km range to 80 km x 0.575 ~ 46 km, and the target at 60 km is outside that.
        var (sim, radar, tgt) = GroundNotchPair(60_000, 100, targetHeading: 0); // crossing
        sim.GroundSensors.Update();
        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void A_Hot_Target_Is_Seen_By_The_Same_Ground_Radar()
    {
        // Same geometry, but the target flies east - directly away from the radar - so its
        // radial velocity is ~300 m/s, outside the notch. The full 80 km range applies
        // and the target at 60 km is seen: same RCS, same range, opposite fate.
        var (sim, radar, tgt) = GroundNotchPair(60_000, 100, targetHeading: Math.PI / 2); // opening
        sim.GroundSensors.Update();
        Assert.Contains(radar.Contacts, c => c.TargetId == tgt.Id);
    }

    [Fact]
    public void A_High_Crossing_Target_Is_Not_Notched_By_A_Ground_Radar()
    {
        // The ground radar's notch is AGL-scaled, not a flat cut: this target crosses the
        // beam (radial 0) but at 8 km AGL the beam is clutter-free, so the notch factor
        // is ~ 1 and the target at 20 km is still seen. (A flat x 0.25 notch would have
        // shrunk the range to 20 km and dropped it - the contrast that makes the ground
        // notch AGL-scaled.)
        var (sim, radar, tgt) = GroundNotchPair(20_000, 8_000, targetHeading: 0); // crossing, high
        sim.GroundSensors.Update();
        Assert.Contains(radar.Contacts, c => c.TargetId == tgt.Id);
    }

    // --- Track persistence / coasting (X11) --------------------------------------

    [Fact]
    public void Coasted_Ground_Contacts_Are_Emitted_In_Stable_TargetId_Order()
    {
        var sim = NewSim(width: 400_000);
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 100_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // Three enemy aircraft, all within the 100 km range (and horizon), with distinct
        // sequential ids (t1 < t2 < t3, in creation order).
        var t1 = NewAircraft(sim, Faction.Blue, new Vec3(40_000, 0, 8_000));
        var t2 = NewAircraft(sim, Faction.Blue, new Vec3(50_000, 0, 8_000));
        var t3 = NewAircraft(sim, Faction.Blue, new Vec3(60_000, 0, 8_000));
        // Add them in a non-id order so the track dictionary's insertion (and, without the
        // fix, enumeration) order differs from the sorted order - this is what makes the
        // assertion below a real regression guard rather than a tautology.
        sim.Aircraft.Add(t3); sim.Aircraft.Add(t1); sim.Aircraft.Add(t2);
        // Record the starting strength so the L5 rule applies: Red started with zero
        // aircraft, so it can never be "wiped out" and the battle keeps running (otherwise
        // sim.Tick() would end on tick one and the ground sensor would stop updating).
        sim.RecordStartingAircraft();

        // Detect all three for a few ticks so each track has a velocity to coast on.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Equal(3, radar.Contacts.Count);

        // Mask all three (beyond the 100 km range) so they coast.
        t1.Pos = new Vec3(150_000, 0, 8_000);
        t2.Pos = new Vec3(160_000, 0, 8_000);
        t3.Pos = new Vec3(170_000, 0, 8_000);
        sim.Tick(0.1);

        // The coasted contacts must be emitted in a stable, spec-defined order (ascending
        // target id), not the dictionary's slot order. This pins the Q1 determinism fix.
        var ids = radar.Contacts.Select(c => c.TargetId).ToList();
        Assert.Equal(3, ids.Count);
        Assert.Equal(ids.OrderBy(i => i).ToList(), ids);
    }

    // --- SAM fire control --------------------------------------------------------

    [Fact]
    public void A_Sam_Site_Selects_And_Launches_On_A_Target_In_Envelope()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 0, 8_000)); // ~13 km, in the 25 km envelope
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        var missilesBefore = sim.Missiles.Count;
        site.Update(sim, 0.1);

        Assert.Equal(a.Id, site.TargetId);
        Assert.Equal(missilesBefore + 1, sim.Missiles.Count);
        Assert.Equal(3, site.Missiles); // one fired
    }

    [Fact]
    public void A_Sam_Site_Does_Not_Launch_At_A_Friendly()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000)); // same faction
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        site.Update(sim, 0.1);

        Assert.Null(site.TargetId);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Sam_Site_Does_Not_Launch_Outside_Its_Envelope()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(30_000, 0, 8_000)); // ~31 km > 25 km launch range
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        site.Update(sim, 0.1);

        Assert.Null(site.TargetId);
        Assert.Empty(sim.Missiles);
    }

    // --- Honest fire gate (no god-view) ------------------------------------------
    // The SAM fire gate must act on the fire-control radar's *estimated* position, not the
    // target's true state. ContactOn sets EstimatedPosition = the true position, so it
    // cannot distinguish the two; this test uses an *offset* estimate to pin the honest path.

    [Fact]
    public void Sam_Launch_Gates_On_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        // The *true* target is ~31 km away - outside the 25 km SAM launch range.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(30_000, 0, 8_000));
        sim.Aircraft.Add(a);

        // But the fire-control radar *estimate* is ~13 km away - inside the envelope. An
        // honest fire gate acts on the estimate (so it launches); a god-view gate would
        // read the true 31 km and refuse.
        var contact = new Contact
        {
            TargetId = a.Id,
            EstimatedPosition = new Vec3(10_000, 0, 8_000), // in envelope
            Range = 10_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        };

        var launched = sim.Weapons.TryLaunchSam(site, contact);

        Assert.True(launched, "The SAM fire gate must use the contact estimate, not the target's true position");
    }

    [Fact]
    public void A_Sam_Site_Reloads_Missiles_Over_Time()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 2)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            ReloadTime = 10, // reload one missile every 10 s
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 0, 8_000));
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        // Fire the full battery until it is empty.
        for (var i = 0; i < 200 && site.Missiles > 0; i++)
            site.Update(sim, 0.1);
        Assert.Equal(0, site.Missiles);

        // The target is now gone, so the site has nothing to fire at - it just reloads.
        a.Alive = false;
        for (var i = 0; i < 150; i++) // 15 s
            site.Update(sim, 0.1);

        Assert.True(site.Missiles > 0, $"Expected the site to have reloaded, got {site.Missiles}");
    }
}

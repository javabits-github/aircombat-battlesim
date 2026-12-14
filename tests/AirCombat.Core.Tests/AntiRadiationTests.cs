using System.IO;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.2(c): anti-radiation seeking - the two roles that share <c>MissileType.IsAntiRadiation</c>:
/// <list type="bullet">
/// <item><b>ARM/SEAD</b>: an air-launched anti-radiation missile selects and homes on the best
/// radiating emitter (a ground SAM site, or a radiating aircraft) - SAM-priority, then nearest -
/// and re-selects if its target stops radiating.</item>
/// <item><b>Home-on-jam</b>: a ground-launched anti-radiation missile (a SAM) locks onto its
/// target's <i>jammer</i> while it transmits - a bright beacon that gives the seeker a tighter
/// lock than the RCS return alone. Jamming is a double-edged sword: it blinds the enemy's
/// sensors (T3.2(a)) but beacons its missiles.</item>
/// </list>
/// The mechanism lives in <c>WeaponsSystem</c> (<c>IsRadiating</c>/<c>IsBeacon</c>/
/// <c>UpdateArmTarget</c>); these tests drive it through the public <c>StepMissiles</c> and
/// entity state. The tests construct missiles directly (bypassing the launch gate) so they
/// pin the seeker behaviour in isolation; the pilot's SEAD trigger is pinned separately.
/// Also (T3.4): the semi-active/active split - a SARH seeker is a passive receiver that
/// only tracks while the launcher's radar illuminates the target, so a target that jams
/// its illuminator blinds it; an active (ARH) seeker is unaffected.
/// </summary>
public class AntiRadiationTests
{
    /// <summary>The shipped ARM type from <c>data/missiles/agm88c.json</c> (the data file is the source of truth).</summary>
    private static MissileType ArmType() =>
        MissileTypeLoader.Load(Path.Combine(TestData.MissilesDataDir(), "agm88c.json"));

    /// <summary>A SAM site (radiating - a live ground radar is always transmitting) at <paramref name="pos"/>.</summary>
    private static SamSite NewSamSite(BattleSimulation sim, Faction faction, Vec3 pos)
    {
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 8)
        {
            Name = faction.ToString() + " SAM",
            Faction = faction,
            Position = pos,
        };
        site.RadarState = RadarState.Search; // operational ground radars radiate continuously
        sim.AddGroundUnit(site);
        return site;
    }

    /// <summary>An early-warning radar (a radiating ground emitter that is not a SAM site).</summary>
    private static GroundRadar NewGroundRadar(BattleSimulation sim, Faction faction, Vec3 pos)
    {
        var radar = new GroundRadar(sim.NextId())
        {
            Name = faction.ToString() + " EW",
            Faction = faction,
            Position = pos,
            Range = 80_000,
            Height = 100,
        };
        radar.RadarState = RadarState.Search;
        sim.AddGroundUnit(radar);
        return radar;
    }

    /// <summary>
    /// A stationary enemy aircraft at <paramref name="pos"/>, with an EW suite whose jammer
    /// state is driven by <paramref name="jamming"/> (the suite's <c>Update</c> is run once so
    /// the private <c>Jamming</c> flag reflects the pilot's <c>JammerOn</c> decision).
    /// </summary>
    private static Aircraft NewTarget(BattleSimulation sim, Faction faction, Vec3 pos, bool jamming)
    {
        var a = NewAircraft(sim, faction, pos, model: ConvModel(jammerRange: 30_000));
        a.Speed = 0; // stationary target - the seeker converges on a fixed point
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
        a.JammerOn = jamming;
        ew.Update(sim); // publishes Jamming (the weapons system reads the suite, not the pilot flag)
        return a;
    }

    /// <summary>Launch an ARM directly at <paramref name="aimAt"/> (bypassing the launch gate).</summary>
    private static Missile LaunchArm(BattleSimulation sim, Aircraft launcher, Vec3 aimAt, int? targetId)
    {
        var type = ArmType();
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = targetId,
            OriginalTargetId = targetId,
            Pos = launcher.Pos,
            Vel = (aimAt - launcher.Pos).Normalized * type.Speed,
            // Skip the post-boost coast so the seeker is live from the first tick - these
            // tests pin the seeker behaviour in isolation, not the boost phase.
            State = MissileState.Seek,
            CoastTime = 0,
        };
        sim.Missiles.Add(m);
        return m;
    }

    /// <summary>Launch a SAM directly at <paramref name="target"/> from <paramref name="site"/>.</summary>
    private static Missile LaunchSam(BattleSimulation sim, SamSite site, Aircraft target)
    {
        var m = new Missile(sim.NextId())
        {
            Type = site.Missile,
            LauncherId = site.Id,
            LauncherIsGround = true,
            Faction = site.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = site.Position + new Vec3(0, 0, 10),
            Vel = (target.Pos - site.Position).Normalized * site.Missile.Speed,
        };
        sim.Missiles.Add(m);
        return m;
    }

    // --- ARM/SEAD: the seeker selects and homes on radiating emitters ----------------

    [Fact]
    public void An_Arm_Homes_On_A_Radiating_Sam_And_Hits_It()
    {
        // The roadmap's named test: an ARM homes on a radiating SAM. A blue fighter launches
        // the ARM at a red SAM site ~28 km away; the site's fire-control radar radiates
        // continuously, so the seeker holds a clean beacon lock all the way in. The ARM is
        // supersonic (the AGM-88C flies ~Mach 2.5), so the ~28 km flight takes ~33 s.
        //
        // The site sits on a 30 m rise, not at z=0: at Mach 2.5 the missile covers 85 m per
        // tick, and StepMissiles checks terrain impact before the swept fuse (the Phase 7
        // ordering - a missile whose next point is below ground is a TerrainImpact). A
        // convergence on a ground-level point target always ends with its endpoint below
        // ground inside the 35 m fuse sphere, so the fuse never runs and the ARM is a
        // TerrainImpact even at a 4 m closest approach. Raised a rise (a radar site on a
        // hill is the honest emplacement anyway), the approach fuses above the ground and
        // the site takes the hit. The ordering itself is pre-C5 semantics - see the C5
        // chronicle in docs/validation-history.md for the battle-scale discussion.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        launcher.Heading = 0.785; // toward the site (northeast)
        sim.Aircraft.Add(launcher);
        var site = NewSamSite(sim, Faction.Red, new Vec3(30_000, 30_000, 30));

        var m = LaunchArm(sim, launcher, site.Position, site.Id);

        var minDist = double.MaxValue;
        for (var i = 0; i < 1200 && m.State != MissileState.Dead; i++)
        {
            sim.Weapons.StepMissiles(0.1);
            minDist = Math.Min(minDist, (m.Pos - site.Position).Length);
        }

        Assert.Equal(MissileState.Dead, m.State);
        // It got inside the proximity fuse (a clean beacon lock converges on the site)...
        Assert.True(minDist < ArmType().Proximity,
            $"The ARM should have closed to the fuse ({ArmType().Proximity} m); closest {minDist:F0} m");
        // ...and the site took damage (the PK roll is deterministic under the fixed seed).
        Assert.True(site.Integrity < 1.0, $"The ARM should have damaged the SAM site (integrity {site.Integrity:F2})");
    }

    [Fact]
    public void An_Arm_Prefers_A_Sam_Site_Over_Nearer_Other_Emitters()
    {
        // SAM-priority: with a SAM site, an early-warning radar, and a radiating aircraft all
        // in seeker range, the ARM selects the SAM site even though the others are nearer.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        sim.Aircraft.Add(launcher);
        var site = NewSamSite(sim, Faction.Red, new Vec3(30_000, 30_000, 0));   // ~28 km - the farthest
        var radar = NewGroundRadar(sim, Faction.Red, new Vec3(20_000, 20_000, 0)); // ~15 km
        var air = NewTarget(sim, Faction.Red, new Vec3(16_000, 16_000, 8_000), jamming: false); // ~9 km

        var m = LaunchArm(sim, launcher, site.Position, targetId: null); // no designation: the seeker picks

        sim.Weapons.StepMissiles(0.1); // one tick: UpdateArmTarget runs before the target is resolved

        Assert.Equal(site.Id, m.TargetId);
    }

    [Fact]
    public void An_Arm_Homes_On_A_Radiating_Aircraft_When_No_Sam_Is_In_Range()
    {
        // The ARM's fallback: with no ground emitter in range, it homes on a radiating
        // (radar-on) aircraft - the user-confirmed "any radiating emitter" scope.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        sim.Aircraft.Add(launcher);
        var air = NewTarget(sim, Faction.Red, new Vec3(16_000, 16_000, 8_000), jamming: false);
        air.RadarOn = true; // radiating (a radar-on aircraft is an emitter)

        var m = LaunchArm(sim, launcher, air.Pos, targetId: null);

        sim.Weapons.StepMissiles(0.1);

        Assert.Equal(air.Id, m.TargetId);
    }

    [Fact]
    public void An_Arm_Ignores_A_Silent_Aircraft()
    {
        // Emission discipline (T2.4b): a stealth aircraft flying silent (radar off) and not
        // jamming is not an emitter - the ARM must not select it.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        sim.Aircraft.Add(launcher);
        var silent = NewTarget(sim, Faction.Red, new Vec3(16_000, 16_000, 8_000), jamming: false);
        silent.RadarOn = false; // silent: no radar, no jammer

        var m = LaunchArm(sim, launcher, silent.Pos, targetId: null);

        sim.Weapons.StepMissiles(0.1);

        Assert.Null(m.TargetId); // no emitter in range - the ARM goes dark
    }

    [Fact]
    public void An_Arm_Reselects_When_Its_Target_Stops_Radiating()
    {
        // The ARM is homing on a SAM site; the site is destroyed mid-flight. The seeker
        // re-selects the next best emitter (the early-warning radar) and resets its track.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        sim.Aircraft.Add(launcher);
        var site = NewSamSite(sim, Faction.Red, new Vec3(30_000, 30_000, 0));
        var radar = NewGroundRadar(sim, Faction.Red, new Vec3(20_000, 20_000, 0));

        var m = LaunchArm(sim, launcher, site.Position, site.Id);
        sim.Weapons.StepMissiles(0.1);
        Assert.Equal(site.Id, m.TargetId); // it is homing on the site

        // The site is destroyed (e.g. by another ARM): it stops radiating.
        site.Alive = false;
        site.Integrity = 0;
        site.RadarState = RadarState.Off;

        m.SeekerTrack = new KalmanTrack(5); // a live (now stale) track on the dead site
        sim.Weapons.StepMissiles(0.1);

        Assert.Equal(radar.Id, m.TargetId); // re-selected the next best emitter
        Assert.NotNull(m.SeekerTrack);      // a fresh track was started on the new emitter
    }

    [Fact]
    public void An_Arm_Goes_Dark_When_No_Emitter_Is_In_Range()
    {
        // Its target stops radiating and no other emitter is in range: the ARM goes dark
        // (no target) and coasts straight on its last velocity until one appears or it
        // runs out of fuel.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 10_000, 8_000));
        sim.Aircraft.Add(launcher);
        var site = NewSamSite(sim, Faction.Red, new Vec3(30_000, 30_000, 0));

        var m = LaunchArm(sim, launcher, site.Position, site.Id);
        sim.Weapons.StepMissiles(0.1);
        Assert.Equal(site.Id, m.TargetId);

        site.Alive = false;
        site.Integrity = 0;
        site.RadarState = RadarState.Off;

        var velBefore = m.Vel;
        sim.Weapons.StepMissiles(0.1);

        Assert.Null(m.TargetId);
        Assert.Equal(velBefore, m.Vel); // coasting straight - no guidance without an emitter
    }

    // --- Home-on-jam: the SAM's missile locks onto the target's jammer ----------------

    [Fact]
    public void HomeOnJam_A_Jamming_Target_Gives_The_Sam_A_Tighter_Seeker_Lock()
    {
        // Two identical battles (same seed): the only difference is that in one the target
        // is jamming. The SAM's anti-radiation seeker locks onto the jammer - a bright
        // beacon - so its measurement noise (and its converged track error) is tighter than
        // the RCS-return lock in the non-jamming battle.
        var (beaconSigma, beaconErr) = RunSamAtTarget(jamming: true);
        var (plainSigma, plainErr) = RunSamAtTarget(jamming: false);

        // The beacon halves the seeker error and drops the range term (a fixed 4 m for the
        // built-in SAM); the plain lock keeps the base + range term (> 8 m).
        Assert.Equal(MissileTypes.Sam.SeekerError * 0.5, beaconSigma, precision: 9);
        Assert.True(plainSigma > MissileTypes.Sam.SeekerError,
            $"The non-jamming lock should keep the base + range term (got {plainSigma:F2} m)");
        // And the tighter measurement noise converges to a tighter track on the target.
        Assert.True(beaconErr < plainErr,
            $"The jamming (beacon) track should be tighter ({beaconErr:F2} m vs {plainErr:F2} m)");
    }

    [Fact]
    public void HomeOnJam_A_NonJamming_Target_Gets_No_Beacon()
    {
        // The double-edged sword cuts both ways: a target that is NOT jamming gives the SAM's
        // seeker no beacon - it falls back to the normal RCS-return lock (base + range term).
        // This is what makes the quiet window (T3.2(b)) worth it: go silent and the enemy's
        // missiles lose their bright beacon.
        var (sigma, _) = RunSamAtTarget(jamming: false);

        Assert.True(sigma > MissileTypes.Sam.SeekerError * 0.5,
            $"A non-jamming target must not beacon (got {sigma:F2} m; the beacon would be {MissileTypes.Sam.SeekerError * 0.5:F2} m)");
    }

    [Fact]
    public void A_SemiActive_Missile_Tracks_While_Its_Illuminator_Holds()
    {
        // T3.4: a semi-active (SARH) seeker is a passive receiver - it can only track while
        // the launcher's radar keeps illuminating the target. With the illuminator (the
        // site's fire-control radar) holding a contact, the seeker activates and tracks.
        var track = RunSarhAtTarget(jamming: false);
        Assert.NotNull(track);
        Assert.True(track.HasFix);
    }

    [Fact]
    public void A_SemiActive_Missile_Is_Blinded_When_The_Target_Jams_Its_Illuminator()
    {
        // T3.4: the target's jammer blinds the illuminator - the site's fire-control radar
        // fails burn-through (T3.2(a)) and holds no contact. The semi-active seeker depends
        // on that illumination, so it never acquires: no track, and the missile coasts
        // straight on its launch solution. This is the core SARH vulnerability that a
        // fire-and-forget active seeker does not have (the control below).
        Assert.Null(RunSarhAtTarget(jamming: true));
    }

    [Fact]
    public void An_Active_Missile_Is_Not_Affected_By_The_Targets_Jammer()
    {
        // Control: an active (ARH) seeker homes on the RCS return autonomously and is not
        // affected by the target's own emissions - jamming does not change its lock quality
        // either way. (It is the launcher's *sensors* that jamming degrades - T3.2(a) -
        // not the missile's active seeker.)
        var jammingSigma = RunArhAtTarget(jamming: true);
        var plainSigma = RunArhAtTarget(jamming: false);

        Assert.Equal(jammingSigma, plainSigma, precision: 9);
    }

    /// <summary>
    /// Runs a SAM at a stationary target (jamming or not) for 10 s and returns the seeker
    /// track's final measurement noise and position error. Same seed => same RNG stream, so
    /// the two runs differ only in the beacon term.
    /// </summary>
    private static (double MeasSigma, double TrackError) RunSamAtTarget(bool jamming)
    {
        var sim = NewSim();
        var site = NewSamSite(sim, Faction.Blue, new Vec3(10_000, 10_000, 0));
        var target = NewTarget(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000), jamming);
        var m = LaunchSam(sim, site, target);

        for (var i = 0; i < 100 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);

        var track = Assert.IsType<KalmanTrack>(m.SeekerTrack);
        Assert.True(track.HasFix);
        return (track.MeasSigma, (track.Position - target.Pos).Length);
    }

    /// <summary>
    /// Runs a ground-launched semi-active (SARH) missile at a stationary target for 10 s
    /// and returns its seeker track (null if the seeker never acquired). The illuminator's
    /// picture on the target is driven by hand (the isolated loop never runs the sensor
    /// step): a fresh contact while the target is not jamming, and none once it jams
    /// (T3.2(a) - the return fails burn-through, so the fire-control radar loses the track).
    /// </summary>
    private static KalmanTrack? RunSarhAtTarget(bool jamming)
    {
        var sim = NewSim();
        var site = NewSamSite(sim, Faction.Blue, new Vec3(10_000, 10_000, 0));
        var target = NewTarget(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000), jamming);
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Sarh,
            LauncherId = site.Id,
            LauncherIsGround = true,
            Faction = site.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = site.Position + new Vec3(0, 0, 10),
            Vel = (target.Pos - site.Position).Normalized * MissileTypes.Sarh.Speed,
        };
        sim.Missiles.Add(m);

        // The fire-control radar's picture on the target. A jamming target fails
        // burn-through (T3.2(a)): the illuminator holds no contact, and a semi-active
        // seeker - which depends on that illumination - cannot track.
        if (!jamming)
        {
            site.Contacts.Add(new Contact
            {
                TargetId = target.Id,
                EstimatedPosition = target.Pos,
                EstimatedVelocity = Vec3.Zero,
                Range = (target.Pos - site.Position).Length,
                Quality = 1.0,
                Source = SensorType.Radar,
            });
        }

        for (var i = 0; i < 100 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);

        return m.SeekerTrack;
    }

    /// <summary>Same as <see cref="RunSarhAtTarget"/> but with an active (ARH) seeker.</summary>
    private static double RunArhAtTarget(bool jamming)
    {
        var sim = NewSim();
        var site = NewSamSite(sim, Faction.Blue, new Vec3(10_000, 10_000, 0));
        var target = NewTarget(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000), jamming);
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Arh,
            LauncherId = site.Id,
            LauncherIsGround = true,
            Faction = site.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = site.Position + new Vec3(0, 0, 10),
            Vel = (target.Pos - site.Position).Normalized * MissileTypes.Arh.Speed,
        };
        sim.Missiles.Add(m);

        for (var i = 0; i < 100 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);

        var track = Assert.IsType<KalmanTrack>(m.SeekerTrack);
        Assert.True(track.HasFix);
        return track.MeasSigma;
    }
}

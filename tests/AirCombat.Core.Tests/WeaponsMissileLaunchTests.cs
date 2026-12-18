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
/// The honest missile fire gate: launch only on the sensor estimate, in envelope
/// (range, aspect, the energy model), with the track-quality and IR-lock fire
/// doctrine (J1 - extracted from WeaponsSystemTests).
/// </summary>
public class WeaponsMissileLaunchTests
{
    // --- Launch envelope ---------------------------------------------------------

    [Fact]
    public void Missile_Launches_When_In_Envelope()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        // 2.5 km ahead: inside the 8 km launch range and inside the IR's aspect-scaled
        // seeker lock (T4.3(b): the contact carries no velocity estimate, so the gate reads
        // the unknown-aspect anchor - 0.7x the 4 km lock = 2.8 km).
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var irBefore = launcher.Loadout.Count(MissileTypes.Ir);
        var launched = sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir);

        Assert.True(launched, "Expected the missile to launch on a target in envelope");
        Assert.Equal(irBefore - 1, launcher.Loadout.Count(MissileTypes.Ir));
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void Launch_Records_The_True_Launch_Range_On_The_Missile()
    {
        // The engagement geometry the shot was fired from: the true launcher-to-target
        // distance at launch (the gate's decision uses the sensor estimate; the record
        // carries the fact - the terminal's battle summary prints it per shot).
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000)); // 2.5 km dead north
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Equal(2_500, sim.Missiles[0].LaunchRange, 6);
    }

    [Fact]
    public void Missile_Does_Not_Launch_Beyond_Its_Range()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 10_000, 8_000)); // 10 km > 8 km launch range
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Missile_Does_Not_Launch_Outside_Its_Aspect()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        launcher.Heading = 0; // facing north
        var target = NewAircraft(sim, Faction.Red, new Vec3(5_000, 0, 8_000)); // due east -> 90° off the nose
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // 90° (1.57 rad) exceeds the IR missile's 1.2 rad aspect limit.
        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Missile_Does_Not_Launch_Without_Ammo()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout());
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Missile_Does_Not_Launch_At_A_Friendly()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var friendly = NewAircraft(sim, Faction.Blue, new Vec3(0, 5_000, 8_000)); // same faction
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(friendly);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(friendly, launcher.Pos), MissileTypes.Ir));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Sarh_Missile_Launches_When_In_Envelope()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Sarh, 2));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000)); // 5 km ahead, in the 12 km envelope
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var launched = sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Sarh);

        Assert.True(launched, "Expected the SARH missile to launch on a target in envelope");
        Assert.Equal(1, launcher.Loadout.Count(MissileTypes.Sarh));
        Assert.Equal(MissileTypes.Sarh, Assert.Single(sim.Missiles).Type);
    }

    [Fact]
    public void Arh_Missile_Launches_When_In_Envelope()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Arh, 2));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 10_000, 8_000)); // 10 km ahead, in the 18 km envelope
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var launched = sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Arh);

        Assert.True(launched, "Expected the ARH missile to launch on a target in envelope");
        Assert.Equal(1, launcher.Loadout.Count(MissileTypes.Arh));
        Assert.Equal(MissileTypes.Arh, Assert.Single(sim.Missiles).Type);
    }

    // --- T1.5: the launch gate on track quality (inverted per T3.1c) --------------
    // A coasted (predicted) or low-quality track is not launch-worthy; a fresh radar
    // contact is. Shot discipline scales with skill (T3.1c): a poor pilot fires on
    // whatever track it has, a top-skill pilot holds fire until the track is good.

    [Fact]
    public void A_Coasted_Contact_Does_Not_Launch_But_A_Fresh_Radar_Contact_Does()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Sarh, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000)); // 5 km ahead, in the 12 km envelope
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // A coasted (predicted) contact: the launch gate refuses it (a pure extrapolation
        // of the last track, not a fresh fix - firing on it wastes the missile).
        var coasted = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            Range = 5_000,
            Quality = 0.3,
            Source = SensorType.Radar,
            IsCoasted = true,
        };
        Assert.False(sim.Weapons.TryLaunchMissile(launcher, coasted, MissileTypes.Sarh));
        Assert.Empty(sim.Missiles);

        // A fresh radar contact (full quality): the launch gate passes.
        var fresh = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            Range = 5_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        };
        Assert.True(sim.Weapons.TryLaunchMissile(launcher, fresh, MissileTypes.Sarh));
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void A_Low_Skill_Pilot_Launches_On_A_Poor_Track_That_A_Top_Skill_Pilot_Would_Reject()
    {
        // A radar track of quality 0.40: above the low-skill bar (0.35) but below the
        // high-skill bar (0.55). The same track is launch-worthy for a poor pilot and not
        // for a top-skill one - shot discipline scales with skill (T3.1c): the poor pilot
        // fires on the marginal track, the expert holds fire until it is good.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000)); // 5 km ahead
        sim.Aircraft.Add(target);

        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            Range = 5_000,
            Quality = 0.40,
            Source = SensorType.Radar,
        };

        var lowSkill = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Sarh, 4), skill: 0.0);
        var highSkill = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Sarh, 4), skill: 1.0);
        sim.Aircraft.Add(lowSkill); sim.Aircraft.Add(highSkill);

        Assert.True(sim.Weapons.TryLaunchMissile(lowSkill, contact, MissileTypes.Sarh),
            "A low-skill pilot should launch on a 0.40-quality track (bar 0.35)");
        Assert.False(sim.Weapons.TryLaunchMissile(highSkill, contact, MissileTypes.Sarh),
            "A top-skill pilot should hold fire on a 0.40-quality track (bar 0.55)");
    }

    [Fact]
    public void Radar_Guided_Missiles_Report_Tracking_While_Seeking()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Sarh, 2));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 23_000, 8_000)); // 3 km ahead
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Sarh));
        var m = Assert.Single(sim.Missiles);

        Assert.Equal(RadarState.Off, m.RadarState); // coasting: the seeker radar is off
        for (var i = 0; i < 20 && m.State == MissileState.Coast; i++)
            sim.Weapons.StepMissiles(0.1);
        Assert.Equal(MissileState.Seek, m.State);
        Assert.Equal(RadarState.Track, m.RadarState); // seeking: the radar is on
    }

    // --- Honest fire gate (no god-view) ------------------------------------------
    // The fire gate must act on the sensor *estimate*, not the target's true state. The
    // ContactOn helper above sets EstimatedPosition = the true position, so it cannot
    // distinguish the two; these tests use an *offset* estimate to pin the honest path.

    [Fact]
    public void Missile_Launch_Gates_On_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        // The *true* target is 10 km ahead - outside the 8 km IR launch range.
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 10_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // But the sensor *estimate* is 2.5 km ahead - inside the envelope (and inside the
        // IR's aspect-scaled seeker lock, T4.3(b)). An honest fire gate acts on the estimate
        // (so it launches); a god-view gate would read the true 10 km and refuse.
        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = new Vec3(0, 2_500, 8_000), // 2.5 km, in envelope
            Range = 2_500,
            Quality = 1.0,
            Source = SensorType.Radar,
        };

        var launched = sim.Weapons.TryLaunchMissile(launcher, contact, MissileTypes.Ir);

        Assert.True(launched, "The fire gate must use the contact estimate, not the target's true position");
    }

    [Fact]
    public void Gun_Fire_Gates_On_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        var shooter = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        // The *true* target is 2 km ahead - outside the 1.5 km gun range.
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_000, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        // But the sensor *estimate* is 500 m ahead - inside the gun range.
        var contact = new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = new Vec3(0, 500, 8_000), // 500 m, in range
            Range = 500,
            Quality = 1.0,
            Source = SensorType.Visual,
        };

        var before = sim.Bullets.Count;
        sim.Weapons.FireGuns(shooter, contact, 0.1);

        Assert.True(sim.Bullets.Count > before,
            "The gun gate must use the contact estimate, not the target's true position");
    }

    // --- T4.3(b): IR launch doctrine - the aspect-scaled seeker lock ----------------
    // An IR seeker acquires on the target's heat signature, so its lock range scales with
    // the signature aspect: a tail chase sees the exhaust plume (full lock range), a
    // head-on aspect sees the cold nose (0.4x). A shot beyond the aspect-scaled lock is
    // not taken - the seeker could not acquire it at launch. The gate reads the contact's
    // estimated position + velocity (honest sensing); a contact with no velocity estimate
    // (ContactOn) reads the unknown-aspect anchor (0.7x, the mean of the front->rear ramp).

    [Fact]
    public void Ir_HeadOn_Beyond_The_Front_Aspect_Lock_Is_Refused()
    {
        // Head-on, the seeker sees the cold nose - the AIM-9X's 8 km lock scales to
        // 0.4x = 3.2 km, so a 4 km head-on shot is not taken (the old gate took it:
        // the seeker's lock would never form, spending the missile on a lock that never
        // acquires). This is a pure aspect-gate refusal - the gate rejects on the lock
        // range before the (pre-existing) no-escape envelope is computed. The launcher
        // faces the target (aspect 0), so nothing else refuses.
        var sim = NewSim();
        var type = TestData.MissileCatalog().Find("AIM-9X")!;
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(type, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 24_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactFlying(target, launcher.Pos, Math.PI), type));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Ir_Rear_Aspect_Inside_The_Full_Lock_Is_Taken()
    {
        // The tail-chase side of the acceptance ("a tail-chase IR shot inside 5 km"):
        // from behind, the seeker sees the exhaust plume - the full 8 km lock applies,
        // and the new gate does not refuse at any tail-aspect range the (pre-existing)
        // envelope allows. 1 km: the no-escape envelope (T2.1b - a maneuvering target
        // breaks after the evade reflex, and the missile must out-turn and out-climb it)
        // is the binding constraint on a tail-chase shot against a 300 m/s target at
        // this speed - ~1.5 km here - and that is the reviewed model, not the new gate.
        // The gate's contribution is the aspect scaling, pinned by the head-on refusal
        // above (same launcher, opposite target heading).
        var sim = NewSim();
        var type = TestData.MissileCatalog().Find("AIM-9X")!;
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(type, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: 0);
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactFlying(target, launcher.Pos, 0.0), type),
            "A tail-chase IR shot inside the seeker's lock range must be taken");
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void Ir_HeadOn_Inside_The_Front_Lock_Is_Taken()
    {
        // Head-on is not refused outright - only beyond the front-aspect lock. At 3 km
        // (inside the AIM-9X's 3.2 km front-aspect lock) the head-on shot is taken: the
        // gate is range-selective by aspect, not a blanket head-on ban.
        var sim = NewSim();
        var type = TestData.MissileCatalog().Find("AIM-9X")!;
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(type, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 23_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactFlying(target, launcher.Pos, Math.PI), type),
            "A head-on IR shot inside the front-aspect lock must be taken");
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void Ir_Below_The_Minimum_Launch_Range_Is_Refused()
    {
        // The minimum launch range (T4.3(b): warhead arming + seeker acquisition
        // distance, 500 m on the IR data): a tail-chase shot at 300 m is refused - the
        // warhead has not armed and the seeker has not acquired - while at 600 m it is
        // taken. The 100 m physical floor still applies to every type.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var near = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_300, 8_000), heading: 0);
        var far = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_600, 8_000), heading: 0);
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(near); sim.Aircraft.Add(far);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactFlying(near, launcher.Pos, 0.0), MissileTypes.Ir),
            "A shot inside the minimum launch range must be refused");
        Assert.Empty(sim.Missiles);
        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactFlying(far, launcher.Pos, 0.0), MissileTypes.Ir),
            "A shot outside the minimum launch range must be taken");
    }

    [Fact]
    public void Radar_Missiles_Are_Unaffected_By_The_Ir_Lock_Gate()
    {
        // The IR doctrine is IR-only: a radar seeker's lock does not scale with the
        // target's heat signature. The same head-on geometry that refuses the AIM-9X at
        // 5 km (front-aspect lock 3.2 km) launches the ARH - its radar lock reaches far
        // beyond the shot regardless of aspect.
        var sim = NewSim();
        var ir = TestData.MissileCatalog().Find("AIM-9X")!;
        var arh = TestData.MissileCatalog().Find("AIM-120D")!;
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(ir, 2).WithMissile(arh, 2), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var contact = ContactFlying(target, launcher.Pos, Math.PI);
        Assert.False(sim.Weapons.TryLaunchMissile(launcher, contact, ir));
        Assert.True(sim.Weapons.TryLaunchMissile(launcher, contact, arh),
            "A radar-guided shot must not be scaled by the IR signature aspect");
    }
}

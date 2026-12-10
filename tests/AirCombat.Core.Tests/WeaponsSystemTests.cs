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
/// Tests for the weapons system: the honest fire gate (launch only on the sensor
/// estimate, in envelope), missile guidance (the seeker steers on its own track),
/// the swept proximity fuse (a fast missile cannot tunnel through the target), and the
/// gun fire-rate accumulator.
/// </summary>
public class WeaponsSystemTests
{
    // --- Launch envelope ---------------------------------------------------------

    [Fact]
    public void Missile_Launches_When_In_Envelope()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        // 2.5 km ahead: inside the 8 km launch range and inside the IR's aspect-scaled
        // seeker lock (T4.3(b): the contact carries no velocity estimate, so the gate reads
        // the unknown-aspect anchor — 0.7× the 4 km lock = 2.8 km).
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        var irBefore = launcher.Loadout.Count(MissileTypes.Ir);
        var launched = sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir);

        Assert.True(launched, "Expected the missile to launch on a target in envelope");
        Assert.Equal(irBefore - 1, launcher.Loadout.Count(MissileTypes.Ir));
        Assert.Single(sim.Missiles);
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
        var target = NewAircraft(sim, Faction.Red, new Vec3(5_000, 0, 8_000)); // due east → 90° off the nose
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
        // of the last track, not a fresh fix — firing on it wastes the missile).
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
        // for a top-skill one — shot discipline scales with skill (T3.1c): the poor pilot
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
        // The *true* target is 10 km ahead — outside the 8 km IR launch range.
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 10_000, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // But the sensor *estimate* is 2.5 km ahead — inside the envelope (and inside the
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
        // The *true* target is 2 km ahead — outside the 1.5 km gun range.
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_000, 8_000));
        sim.Aircraft.Add(shooter); sim.Aircraft.Add(target);

        // But the sensor *estimate* is 500 m ahead — inside the gun range.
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

    // --- T4.3(b): IR launch doctrine — the aspect-scaled seeker lock ----------------
    // An IR seeker acquires on the target's heat signature, so its lock range scales with
    // the signature aspect: a tail chase sees the exhaust plume (full lock range), a
    // head-on aspect sees the cold nose (0.4×). A shot beyond the aspect-scaled lock is
    // not taken — the seeker could not acquire it at launch. The gate reads the contact's
    // estimated position + velocity (honest sensing); a contact with no velocity estimate
    // (ContactOn) reads the unknown-aspect anchor (0.7×, the mean of the front→rear ramp).

    [Fact]
    public void Ir_HeadOn_Beyond_The_Front_Aspect_Lock_Is_Refused()
    {
        // Head-on, the seeker sees the cold nose — the AIM-9X's 8 km lock scales to
        // 0.4× = 3.2 km, so a 4 km head-on shot is not taken (the old gate took it:
        // the seeker's lock would never form, spending the missile on a lock that never
        // acquires). This is a pure aspect-gate refusal — the gate rejects on the lock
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
        // from behind, the seeker sees the exhaust plume — the full 8 km lock applies,
        // and the new gate does not refuse at any tail-aspect range the (pre-existing)
        // envelope allows. 1 km: the no-escape envelope (T2.1b — a maneuvering target
        // breaks after the evade reflex, and the missile must out-turn and out-climb it)
        // is the binding constraint on a tail-chase shot against a 300 m/s target at
        // this speed — ~1.5 km here — and that is the reviewed model, not the new gate.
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
        // Head-on is not refused outright — only beyond the front-aspect lock. At 3 km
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
        // distance, 500 m on the IR data): a tail-chase shot at 300 m is refused — the
        // warhead has not armed and the seeker has not acquired — while at 600 m it is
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
        // 5 km (front-aspect lock 3.2 km) launches the ARH — its radar lock reaches far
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

    // --- Guidance ----------------------------------------------------------------

    [Fact]
    public void Missile_Guidance_Turns_Toward_The_Target()
    {
        var sim = NewSim();
        // Launch from the map *center* (not a corner): the seeker's small position error
        // makes the missile drift a metre or two, and a corner launch would push it
        // outside the battle area, where X13's bounds check destroys it before it can
        // turn. The target starts *off-axis* — 1.4 km east, 2.3 km north of the launcher
        // (≈2.7 km, inside the IR's aspect-scaled seeker lock, T4.3(b)) — a crossing shot
        // the missile must turn onto. (T4.3(a): the old geometry moved
        // the target to the side mid-flight; PN's command scales with the closing speed,
        // so a pure beam aspect — the target due abeam, V_c = 0 — gets no command at all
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
    // agile (high ClMax·S/m) missile whose available aero g exceeds its 45 g design cap at
    // this altitude (T2.1), so its turn authority is design-limited — the same ~0.5 rad/s
    // the pre-T2.1 constant-45 g missile had. A built-in IR would be aero-limited here and
    // could not out-turn a fast evader, which is a (correct) T2.1 result but would
    // confound the seeker assertion this test exists to make.

    [Fact]
    public void An_Agile_Missile_Closes_On_A_Turning_Target()
    {
        var sim = NewSim();
        // An agile short-range missile: its high ClMax·S/m keeps the available aero g (T2.1)
        // above the 45 g design cap, so it turns at the (design) limit — enough authority to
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
        // 1/(q·S), so in dense air the agile missile bleeds less speed while pulling its
        // 45 g design limit — it sustains the turn long enough to close in. (Also more
        // realistic: IR missiles are short-range weapons that engage low.)
        var center = new Vec3(20_000, 20_000, 1_000);
        // A sustained evading turn (~2 g): a clear turn a constant-velocity seeker lags and
        // misses on, but gentle enough that the agile missile tracks it without bleeding so
        // much speed (to high-g induced drag) that it decays out of the turn before the fuse.
        const double R = 2_000, V = 200, omega = V / R;
        const double gap = 2_000;

        // Target flying a circle (continuously turning).
        var target = NewAircraft(sim, Faction.Red, center + new Vec3(R, 0, 0));
        target.Bank = 1.0; // hard turn → counts as evading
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
        // + launcher airspeed). It still closes on the turning target via the Kalman seeker —
        // well inside the ~300 m a constant-velocity seeker would miss by — but the slower
        // start widens the closest approach, so the threshold is relaxed to match.
        Assert.True(minDist < 200,
            $"The agile missile should close on the turning target (closest approach {minDist:F0} m)");
    }

    // --- T1.2: guidance authority is a load-factor limit, not an angular rate ----
    // A missile's turn rate follows from its g limit and its speed (ω = n·g/V), so a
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
        // turn rate (ω = n·g/V), so the clean Kalman seeker compensates for more of the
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
        // ~50° bearing — so the missile must turn hard to chase it, with no teleport and
        // no transient. (A dead-north far target would re-acquire on a collision course —
        // no turn, no bleed — and a teleported target kicks the seeker's velocity estimate
        // into making the aspect look non-closing: PN's command scales with the closing
        // speed, and V_c ≤ 0 gets no command at all — the honest PN beam weakness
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
        // that limit — well above the ~1 g of straight flight, which is what makes the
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
    // that is fleeing slower than it. Beyond the no-escape zone (MaxRange·(1−Vt/Speed))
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
        // 0 = north) — beyond the ~70 km no-escape zone.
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
        // closing to the proximity fuse — so it never hits.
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
        // Target 80 km north, fleeing north at 300 m/s — beyond the ~70 km no-escape zone.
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
    // a clean closing path stays on it — no over-correction.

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
        // the estimate stays valid. Then the contact drops (the datalink picture is lost) —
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
        // and the contact drops — the missile's last estimate is stale, so the pitbull flies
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
        // launches — but it is aimed off the target.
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
        // (the datalink picture is lost) — the missile goes pitbull on the stale estimate.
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
        // The target: 50 km north — outside the 40 km seeker range, so the shot opens on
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

        // Phase 1: the picture holds — midcourse guidance on a fresh estimate. The missile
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
        // cold, putting the target outside the ±60° illumination gimbal. A semi-active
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
        // target, but its *own* radar picture has only a passive (IRST) track — it is not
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
    // jammer's envelope, below the skill-scaled launch bar — so a BVR engagement against
    // a jamming defender degenerates to visual-range shots. An ARH missile homes on its
    // *own* seeker after launch: the launcher's track only cues it and feeds midcourse
    // updates, so a jamming-degraded but fresh (non-coasted) radar fix is enough to
    // launch one. A SARH keeps the full bar — its terminal homing rides the launcher's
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
        // predicate and flag — decision/gate agreement, the T4.3(c) rule): the same
        // jamming-degraded but fresh radar fix (quality 0.40, below the 0.45 bar for a
        // default-skill launcher) launches the ARH and holds the SARH. Geometry is the
        // illumination test's proven-flying 50 km shot — only the Fox number and the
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
        // data-linked picture (Contacts) — only the antenna pointing has changed — so a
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

    // --- Terminal Pk (T2.2: miss-distance lethality) ------------------------------
    // The terminal Pk is a function of the miss distance and the warhead's lethal radius
    // (Pk = L²/(L² + d²) × base Pk × weather, plus an IR rear-hemisphere factor), not a
    // flat coin flip. These tests pin the shape of that function: monotonic in the miss
    // distance, 1.0 at a 0 m miss, 0.5 at one lethal radius.

    /// <summary>
    /// A missile of <paramref name="type"/> placed exactly <paramref name="missDistance"/>
    /// from a target, with the target→missile direction at <paramref name="aspectAngle"/>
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
        var sim = NewSim(); // clear weather → MissileFactor 1.0
        var type = MissileTypes.Sarh; // radar-guided → no aspect factor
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
        var sim = NewSim(); // clear weather → MissileFactor 1.0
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
        };
        var (m, t) = TerminalPair(sim, type, 25);
        var pk = sim.Weapons.TerminalPk(m, t, 25);
        // 15²/(15²+25²) = 225/850 ≈ 0.265 → well below the base Pk: a miss, not a kill.
        Assert.Equal(0.8 * 225.0 / 850.0, pk, 3);
        Assert.True(pk < 0.35 * type.Pk, $"Expected a 25 m miss to be a miss (Pk {pk:F3})");
    }

    [Fact]
    public void Ir_Rear_Aspect_Boosts_The_Terminal_Pk()
    {
        // An IR missile approaching from behind the target has a clear view of the
        // high-IR-signature tail/engines — a rear-aspect shot is a good kill.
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
        // MissileFactor = 1 − 0.4·precip − 0.2·cloud = 0.4 in a full storm.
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
        sim.Weapons.FireGuns(shooter, contact, 0.1); // 20 rounds/s × 0.1 s = 2 rounds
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

        // 1 s of firing at 20 rounds/s → exactly 20 rounds (the fractional accumulator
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
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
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
        // 6000 rpm = 100 rounds/s × 0.1 s = 10 rounds — the spec's rate, not the generic 20/s.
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

        // ... and the M61's 20 mm round carries ~17× the energy of the reference .303,
        // so it does ~17× the generic gun's damage per hit.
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
            StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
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
        // W5 — the WWII gun-Pk suspect (docs/validation.md): the fixed sight cone alone
        // did not degrade with range the way real gunnery does. The lead-error term
        // (½·a·tGo²) makes the second doubling of range cost more error than the first:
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
        // A faster round arrives sooner (smaller tGo) — less time for the target to
        // maneuver off the lead point — so at the same range and accuracy it carries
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
        // C2 — the WWII gun-Pk lever (docs/validation.md): a round's damage scales with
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
        // A round whose path passes 14 m off the target — inside the 20 m sweep, beyond
        // the 8 m lethal radius — resolves as a hit at half the round's damage
        // ((20−14)/(20−8) = 0.5), not the full damage the old model dealt for every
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
        Assert.Equal(integrityBefore - 0.01, target.Integrity, 9); // 0.02 × 0.5 — half damage
    }

    [Fact]
    public void Bullet_Outside_The_Sweep_Deals_No_Damage()
    {
        // A round that passes 25 m off — beyond the 20 m sweep — never resolves against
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

    // --- Decoy → re-acquire (R7) ---------------------------------------------------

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
            // once its propellant is exhausted — this one is past burnout at Age = 10).
            Vel = new Vec3(-200, 0, 0),
        };
        sim.Missiles.Add(m);

        // Step until Age − DecoyAge exceeds the 3.0 s ReacquireDelay. (31 ticks to absorb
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

        // An IR missile (ReacquireDelay = 0): a decoy is permanent — the seeker locks onto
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

    // --- W3(b): the fuze consequence — inside the lethal radius is a kill -------------
    // Before W3(b) every successful fuze roll applied 0.5–0.9 integrity damage, so a
    // single missile hit could never kill a pristine jet — kills came only from second
    // hits on wounded targets. A warhead detonating inside its lethal radius is an
    // airframe kill (the fragmentation energy density there is catastrophic); outside
    // it, the wound semantics apply (the T4.3(c) attrition model: a hit that survives
    // wounds and degrades the jet).

    /// <summary>
    /// A test warhead with the shipped big radar missiles' shape: a 15 m lethal radius
    /// inside a 25 m proximity fuze (the AIM-120D declares 15.2/25).
    /// </summary>
    private static MissileType LethalWarhead() => new()
    {
        Name = "TestLethal", FoxNumber = 3, IsRadarGuided = true,
        Speed = 1_000, MaxRange = 100_000, LaunchRange = 60_000, LockRange = 50_000,
        MaxAspect = 1.0, MaxTurnG = 40, Pk = 0.95, Proximity = 25, LethalRadius = 15,
        SeekerRange = 30_000, SeekerError = 8,
    };

    private static SamSite NewSite(BattleSimulation sim)
    {
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 8)
        {
            Name = "Red SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        site.RadarState = RadarState.Search;
        sim.AddGroundUnit(site);
        return site;
    }

    [Fact]
    public void A_Hit_Inside_The_Lethal_Radius_Is_A_Kill_Not_A_Wound()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(target);

        // 5 m — inside the 15 m lethal radius: the detonation destroys the airframe.
        var killed = sim.Weapons.ApplyMissileHitOnAircraft(target, 5.0, LethalWarhead(), "TestLauncher");

        Assert.True(killed, "a detonation inside the lethal radius must kill");
        Assert.False(target.Alive);
        Assert.Equal(0.0, target.Integrity, 9);
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Kill);
    }

    [Fact]
    public void The_Lethal_Radius_Boundary_Is_Inclusive()
    {
        // fuseDist == EffectiveLethalRadius kills: the geometry term treats L as "the Pk
        // halves here", so at-or-inside L a successful roll is lethal.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.ApplyMissileHitOnAircraft(target, 15.0, LethalWarhead(), "TestLauncher"));
        Assert.False(target.Alive);
    }

    [Fact]
    public void A_Hit_Outside_The_Lethal_Radius_Wounds_A_Pristine_Jet()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(target);

        // 20 m — inside the 25 m fuze but outside the 15 m lethal radius: the wound
        // semantics (0.5–0.9 damage) still apply, so the jet survives one hit.
        var killed = sim.Weapons.ApplyMissileHitOnAircraft(target, 20.0, LethalWarhead(), "TestLauncher");

        Assert.False(killed, "a detonation outside the lethal radius wounds, it does not kill");
        Assert.True(target.Alive);
        Assert.InRange(target.Integrity, 0.1 - 1e-9, 0.5 + 1e-9);
    }

    [Fact]
    public void A_Wounded_Jet_Is_Finished_Off_By_An_Outside_Lethal_Hit()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        target.Integrity = 0.4; // already wounded (the T4.3(c) attrition regime)
        sim.Aircraft.Add(target);

        // Any wound (0.5–0.9) on a 0.4-integrity jet is fatal — the attrition path
        // (second hits finishing wounded jets) is unchanged by W3(b).
        var killed = sim.Weapons.ApplyMissileHitOnAircraft(target, 20.0, LethalWarhead(), "TestLauncher");

        Assert.True(killed);
        Assert.False(target.Alive);
    }

    [Fact]
    public void A_Ground_Unit_Hit_Inside_The_Lethal_Radius_Is_Destroyed()
    {
        var sim = NewSim();
        var site = NewSite(sim);

        var killed = sim.Weapons.ApplyMissileHitOnGround(site, 5.0, LethalWarhead(), "TestLauncher");

        Assert.True(killed);
        Assert.False(site.Alive);
        Assert.Equal(RadarState.Off, site.RadarState); // the destroyed emitter goes dark
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Kill);
    }

    [Fact]
    public void A_Ground_Unit_Hit_Outside_The_Lethal_Radius_Wounds()
    {
        var sim = NewSim();
        var site = NewSite(sim);

        // 20 m with a 15 m lethal radius: the wound semantics — integrity drops, the
        // site survives (a wounded emitter keeps fighting, per the attrition model).
        var killed = sim.Weapons.ApplyMissileHitOnGround(site, 20.0, LethalWarhead(), "TestLauncher");

        Assert.False(killed);
        Assert.True(site.Alive);
        Assert.InRange(site.Integrity, 0.1 - 1e-9, 0.5 + 1e-9);
    }
}

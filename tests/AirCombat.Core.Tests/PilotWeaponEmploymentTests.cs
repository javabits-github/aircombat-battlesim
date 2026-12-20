using AirCombat.Core;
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
/// Tests for the pilot's weapon-employment layer (<see cref="PilotWeaponEmployment"/>):
/// honest target acquisition and aim (the pilot acts only on its own sensor picture -
/// no god view), the launch-envelope gates (the sensor-range gate, the aspect-scaled
/// IR seeker lock, the stealth emission-control relaxation), the data-link fire-control
/// coordination, and the post-launch crank (T2.1c). Every test drives the pilot through
/// its public surface (no collaborator internals).
/// </summary>

public class PilotWeaponEmploymentTests
{
    // --- Post-launch crank (T2.1c) ----------------------------------------------------

    [Fact]
    public void A_Pilot_Cranks_After_A_Launch_To_Outrun_A_Counterattack()
    {
        var sim = NewSim();
        // A single IR missile: the pilot fires it once and cannot re-launch (no gate stops
        // a re-shot at the same WVR target), so the post-launch spread runs to completion.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 1));
        sim.Aircraft.Add(a);
        // 2.5 km ahead: inside the IR's aspect-scaled seeker lock (T4.3(b)) and inside
        // visual range (6 km) - WVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope -> Attack -> launch (Fox 1) -> combat spread
        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver);

        // Run the 5 s combat spread to completion, then a few more ticks: the maneuver is
        // over, so the pilot navigates to the intercept point (2.5 km away - close enough
        // that NavigateTo drops the afterburner).
        for (var i = 0; i < 55; i++)
            pilot.Update(sim, 0.1);

        // The post-launch crank (T2.1c) keeps the afterburner on for a short window after
        // the launch, closing the NavigateTo gap (it only cranks for a > 10 km target).
        // The maneuver is over, so this is the crank, not the spread.
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        Assert.True(a.Afterburner, "The post-launch crank should keep the afterburner on");
    }

    // --- Honest target acquisition (no god view) ---------------------------------

    [Fact]
    public void The_Pilot_Only_Acquires_Targets_In_Its_Sensor_Picture()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000)); // 2.5 km ahead, in envelope (T4.3(b): the aspect-scaled seeker lock)
        var c = NewAircraft(sim, Faction.Red, new Vec3(30_000, 30_000, 8_000)); // NOT in A's picture
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        // A's sensor picture contains only B; C is present in the world but undetected.
        a.Contacts.Add(ContactOn(b, a.Pos));

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        Assert.Equal(PilotState.Engage, pilot.State);

        pilot.Update(sim, 0.1);

        // The pilot must engage B (the contact it actually sees), never C (which it cannot see).
        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.NotNull(pilot.TargetId);
        Assert.Equal(b.Id, pilot.TargetId!.Value);
    }

    // --- Honest aim (no god-view) ------------------------------------------------
    // The pilot must steer using the sensor *estimate*, not the target's true position.
    // The contact below carries an estimate in a different direction than the true
    // target; this test pins that the pilot's reaction follows the estimate.

    [Fact]
    public void The_Pilot_Aims_At_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        // At the map center (away from the edge, so the boundary override does not fire),
        // facing north.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        sim.Aircraft.Add(a);
        // The *true* target is due west (90° off the nose, to the left).
        var b = NewAircraft(sim, Faction.Red, new Vec3(15_000, 20_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        // The sensor *estimate* is due north (straight ahead) - 2.5 km, in the IR envelope
        // (T4.3(b): the aspect-scaled seeker lock).
        a.Contacts.Add(new Contact
        {
            TargetId = b.Id,
            EstimatedPosition = new Vec3(20_000, 22_500, 8_000), // due north
            EstimatedVelocity = Vec3.Zero,
            Range = 2_500,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        pilot.Update(sim, 0.1);

        // The contact is in the IR envelope, so the pilot fires and then starts a combat
        // spread: it turns *away* from the contact estimate (left, negative). If it
        // (wrongly) used the *true* position (due west) the spread would turn right.
        Assert.True(pilot.TurnCommand < -0.1,
            $"Expected the pilot to spread away from the contact estimate (left), got TurnCommand {pilot.TurnCommand:F2}");
    }

    // --- Sensor-range launch gate -------------------------------------------------

    /// <summary>
    /// A leader with one missile type, an enemy contact <paramref name="targetDist"/> m
    /// dead ahead, and an Engage order - the shape of the Fox-call tests, with a
    /// configurable radar range and sensor-range gate.
    /// </summary>
    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) GateSetup(
        double radarRange, double sensorPct, MissileType missile, double targetDist)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(missile, 4), heading: 0, model: ConvModel(radarRange));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000 + targetDist, 8_000));
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, SensorRangePct = sensorPct };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, pilot, a, b);
    }

    [Fact]
    public void A_RadarGuided_Missile_Waits_Until_The_Contact_Is_Inside_The_Sensor_Gate()
    {
        // Radar range 15 km, gate 0.9 -> 13.5 km. The ARH's own launch range is 18 km, so
        // the contact at 15 km is in the missile's envelope but outside the gate: the
        // pilot must wait, not fire.
        var (sim, pilot, a, b) = GateSetup(15_000, 0.9, MissileTypes.Arh, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State); // still waiting, not Attack
        Assert.Empty(sim.Missiles);
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Fox 3"));
    }

    [Fact]
    public void A_RadarGuided_Missile_Launches_Once_The_Contact_Is_Inside_The_Sensor_Gate()
    {
        // Same setup, but the contact at 13 km is inside the 13.5 km gate -> launch.
        var (sim, pilot, a, b) = GateSetup(15_000, 0.9, MissileTypes.Arh, 13_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
        Assert.Contains(RadioCalls(sim), m => m.Contains("Fox 3"));
    }

    [Fact]
    public void The_Sensor_Gate_Is_A_NoOp_At_The_Default()
    {
        // At the default 1.0 the gate never binds: the contact at 15 km is inside the
        // ARH's 18 km launch range and the missile launches.
        var (sim, pilot, a, b) = GateSetup(15_000, 1.0, MissileTypes.Arh, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void The_Sensor_Gate_Does_Not_Affect_Ir_Missiles()
    {
        // Radar range 2.5 km, gate 0.9 -> 2.25 km. The contact at 2.5 km is outside the gate
        // but inside the IR's aspect-scaled seeker lock (T4.3(b): 2.8 km at the
        // unknown-aspect anchor): the IR is not radar-guided, so it launches regardless of
        // the gate.
        var (sim, pilot, a, b) = GateSetup(2_500, 0.9, MissileTypes.Ir, 2_500);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
        Assert.Contains(RadioCalls(sim), m => m.Contains("Fox 1"));
    }

    [Fact]
    public void An_Ir_Shot_Beyond_The_AspectScaled_Lock_Is_Not_Taken()
    {
        // T4.3(b): the pilot's envelope decision agrees with the fire gate (the codebase's
        // explicit agreement rule). A head-on contact at 5 km is beyond the IR's
        // front-aspect seeker lock (0.4x the 4 km lock = 1.6 km): the pilot does not plan
        // the shot - it stays Engage with no missile and no Fox 1 - because the gate would
        // refuse it anyway. (The tail-chase side of the pair is the gate test
        // Ir_Rear_Aspect_Inside_The_Full_Lock_Is_Taken; the canary pins the fly-out.)
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactFlying(b, a.Pos, Math.PI));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Fox 1"));
    }

    // --- Emission control (T2.4b): silent stealth attack entry ----------------------

    /// <summary>
    /// A leader with one ARH, an enemy <paramref name="targetDist"/> m dead ahead with a
    /// fabricated <paramref name="source"/> contact, and an Engage order - the shape of
    /// the gate tests, with a stealth-flagged airframe and a configurable contact.
    /// </summary>
    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) StealthSetup(
        bool stealth, SensorType source, double targetDist, bool coasted = false)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: stealth));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000 + targetDist, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(new Contact
        {
            TargetId = b.Id,
            EstimatedPosition = b.Pos,
            Range = targetDist,
            Quality = 0.7,
            Source = source,
            IsCoasted = coasted,
        });
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, pilot, a, b);
    }

    [Fact]
    public void A_Stealth_Pilot_Enters_Attack_On_A_Fresh_Passive_Irst_Contact()
    {
        // The deadlock breaker: a stealth jet flying silent (radar off) may hold only a
        // passive (IRST) picture, which is never launch-worthy - yet it must still be able
        // to enter Attack on a fresh in-envelope contact. The launch itself stays strict:
        // the passive picture is not fire-control, so no missile fires on it.
        var (sim, pilot, a, b) = StealthSetup(stealth: true, SensorType.InfraredSearch, 15_000);
        a.RadarOn = false; // silent running

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.True(a.RadarOn, "entering Attack turns the radar on");
        Assert.Empty(sim.Missiles); // the passive picture is not launch-worthy - no missile fires on it
    }

    [Fact]
    public void A_Non_Stealth_Pilot_Does_Not_Attack_On_A_Passive_Irst_Contact()
    {
        // The relaxation is stealth-only: a non-stealth airframe with the same passive
        // picture keeps the pre-T2.4b behaviour (the quality gate blocks the attack).
        var (sim, pilot, a, b) = StealthSetup(stealth: false, SensorType.InfraredSearch, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Stealth_Pilot_Does_Not_Attack_On_A_Coasted_Contact()
    {
        // Even for a stealth airframe, a coasted (purely predicted) contact never counts
        // as in-envelope - the relaxation is for fresh passive fixes only.
        var (sim, pilot, a, b) = StealthSetup(stealth: true, SensorType.InfraredSearch, 15_000, coasted: true);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Silent_Stealth_Intercept_Turns_The_Radar_On_And_Fires_On_The_Live_Fix()
    {
        // The roadmap's end-to-end acceptance: a stealth jet flying silent is absent from
        // the enemy's RWR (its IRST picture emits nothing) but still detects the target;
        // it enters Attack on the passive picture, turns its radar on, and fires on the
        // live radar fix that appears the next tick - silent until launch.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: true));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 27_000, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = b };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // The jet is already flying silent (the pilot's discipline keeps it so: stealth +
        // Engage). The target sits 7 km dead ahead - inside the 18 km IRST (side aspect,
        // high altitude) but outside the 6 km visual range, so the jet must turn its radar
        // on for a fire-control fix. 7 km also keeps the shot below the ARH's 7.5 km loft
        // threshold (0.25 x MaxRange), so the envelope check rides the gate's direct profile.
        a.RadarOn = false;

        sim.Tick(0.1); // the IRST sees the target; the radar is off

        Assert.Equal(PilotState.Attack, pilot.State); // entered Attack on the passive picture
        Assert.True(a.RadarOn);                      // ...and turned the radar on to get a fix
        Assert.Empty(sim.Missiles);                  // ...but did not fire on the passive picture
        Assert.False(ew.RwrAlert, "while silent, the stealth jet must be absent from the target's RWR");

        sim.Tick(0.1); // the live radar fix appears -> launch

        var m = Assert.Single(sim.Missiles);
        Assert.Equal(a.Id, m.LauncherId);
        Assert.Equal(b.Id, m.TargetId);
        Assert.True(ew.RwrAlert, "the target's RWR alerts once the stealth jet's radar is on");
        Assert.Equal(a.Id, ew.RwrTrackerId);
    }

    [Fact]
    public void A_Silent_Stealth_Intercept_Still_Receives_Datalink_Tracks()
    {
        // The roadmap's third criterion: a silent stealth jet (radar off) still receives
        // its allies' tracks over the data link - the datalink is independent of its own
        // radar, so networked fire control works even while flying silent. And it stays
        // absent from the target's RWR: the alert comes from the mate's radar, not from
        // the silent jet.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: true));
        var mate = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 8_000), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 45_000, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(mate); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(mate);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = b };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // The silent jet's own sensors do not reach the target at 25 km (beyond the
        // 18 km IRST at this aspect); the mate's 45 km radar does. The target is beyond
        // the ARH's 18 km launch range, so the jet keeps closing silently instead of
        // attacking.
        a.RadarOn = false;

        for (var i = 0; i < 5; i++) sim.Tick(0.1);

        var contact = Assert.Single(a.Contacts, c => c.TargetId == b.Id);
        Assert.Equal(SensorType.Radar, contact.Source); // the mate's fix, shared over the datalink
        Assert.False(a.RadarOn, "the silent jet must keep its radar off");
        Assert.True(pilot.State == PilotState.Engage,
            $"out of the missile envelope: the jet keeps closing (state {pilot.State})");
        Assert.True(ew.RwrAlert);
        Assert.True(ew.RwrTrackerId == mate.Id,
            $"the target's RWR must see the mate's radar, not the silent jet's (tracker {ew.RwrTrackerId})");
    }

    // --- Data-link fire-control coordination -------------------------------------

    /// <summary>
    /// A live long-range (radar-guided, air-launched) ARH from <paramref name="launcher"/>
    /// at <paramref name="target"/>, added to the world so the data link can see it and
    /// rebuild the engagement picture.
    /// </summary>
    private static void AddLiveArh(BattleSimulation sim, Aircraft launcher, Aircraft target)
    {
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Arh,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = (launcher.Pos + target.Pos) / 2,
            Vel = (target.Pos - launcher.Pos).Normalized * MissileTypes.Arh.Speed,
        };
        sim.Missiles.Add(m);
    }

    [Fact]
    public void Data_Link_Shares_The_Engagement_Picture()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_500, 20_000, 8_000)); // data-link mate
        var c = new Aircraft(sim.NextId()) // no data link: only knows its own shots
        {
            Callsign = "Blue", Faction = Faction.Blue, Model = ConvModel(dataLink: false),
            Loadout = new Loadout(),
            Pos = new Vec3(21_000, 20_000, 8_000), Heading = 0, Speed = 300, Fuel = 2_000,
        };
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000));
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c); sim.Aircraft.Add(target);

        AddLiveArh(sim, a, target); // a has a live ARH on the target
        sim.DataLink.Update();

        // a's own shot is in its engaged set...
        Assert.Contains(target.Id, a.EngagedTargets);
        // ...and the data link shares it with the data-link mate...
        Assert.Contains(target.Id, b.AlliedEngagedTargets);
        // ...but the non-data-link airframe only knows its own (empty) set, so it is never
        // blocked by a mate's shot.
        Assert.DoesNotContain(target.Id, c.AlliedEngagedTargets);
        Assert.Empty(c.EngagedTargets);
    }

    [Fact]
    public void A_Target_Already_Engaged_By_A_Live_Missile_Blocks_Further_LongRange_Shots()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_500, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000)); // 15 km ahead
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(target);

        var sa = new Squadron { Name = "A", Faction = Faction.Blue };
        sa.Members.Add(a);
        var sb = new Squadron { Name = "B", Faction = Faction.Blue };
        sb.Members.Add(b);
        var pilotA = new Pilot { Aircraft = a, Squadron = sa };
        var pilotB = new Pilot { Aircraft = b, Squadron = sb };
        sim.AddPilot(pilotA); sim.AddPilot(pilotB);

        // a detects the target; b gets it via the data link. a already has a live ARH on it.
        a.OwnContacts.Add(ContactOn(target, a.Pos));
        AddLiveArh(sim, a, target);
        sim.DataLink.Update();

        // Both are in the ARH envelope (15 km < 18 km launch range, dead ahead); each
        // acquires the target from its own sensor picture (a directly, b via the data link).
        sa.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        sb.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);

        // The target already has a live long-range missile on it, so neither airframe
        // launches another: a holds fire (no double-tap) and b holds fire (a mate has it).
        Assert.Equal(4, a.Loadout.Count(MissileTypes.Arh));
        Assert.Equal(4, b.Loadout.Count(MissileTypes.Arh));
    }

    [Fact]
    public void A_Failed_Shot_Frees_The_Target_For_ReEngagement()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000)); // 15 km ahead
        sim.Aircraft.Add(a); sim.Aircraft.Add(target);
        var sq = new Squadron { Name = "A", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.OwnContacts.Add(ContactOn(target, a.Pos));

        // First: a live ARH is on the target -> the gate holds fire (no double-tap).
        AddLiveArh(sim, a, target);
        sim.DataLink.Update();
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        pilot.Update(sim, 0.1);
        Assert.Equal(4, a.Loadout.Count(MissileTypes.Arh)); // held fire

        // The missile resolves (expires) -> the target leaves the engaged set -> a may fire.
        sim.Missiles.Single().State = MissileState.Dead;
        sim.Missiles.Clear();
        sim.DataLink.Update();
        pilot.Update(sim, 0.1);
        Assert.Equal(3, a.Loadout.Count(MissileTypes.Arh)); // re-engaged
    }

}
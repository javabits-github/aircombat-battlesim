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
/// Tests for the pilot's physiology layer (<see cref="PilotPhysiology"/>): the reaction
/// gate (the per-kind reflex delays, the armed-decision window and its re-validation,
/// the gate's scope and priority), the G-LOC black-out (the skill-scaled g-limit, the
/// exposure decay, the recovery), the situational awareness under workload, and the
/// reaction variance. Every test drives the pilot through its public surface (no
/// collaborator internals).
/// </summary>

public class PilotPhysiologyTests
{
    // --- Reaction delay (human reaction time) ------------------------------------
    // Discrete, edge-triggered decisions (evade, SAM break, RTB, attack entry, ...) are
    // held for the pilot's reaction time before they apply. The delay is scaled per
    // decision kind: a missile-approach warning to break is a trained reflex (25% of
    // ReactionTime) and a SAM break-away is 35%; deliberate tactical decisions (attack
    // entry, disengage, RTB, a new maneuver) use the full value. While the gate is armed
    // the pilot keeps flying its current plan; on expiry the pending decision is
    // re-validated and applied only if it is still warranted. These pin that behaviour.
    // (A directly-constructed pilot defaults to ReactionTime = 0 - no delay - so the
    // tactics tests (now in the sibling files) are unaffected;
    // these set it explicitly.)

    [Fact]
    public void An_Inbound_Missile_Is_Evaded_After_The_Short_Reflex_Delay_Not_The_Full_Reaction_Time()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // 2 s of tactical reaction time -> a 0.5 s evade reflex (25%).
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, within the 7 km missile-approach band - seeker
        // active (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the 0.5 s reflex has not elapsed, so the pilot is not in Evade.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Evade,
            "The pilot should not have evaded yet (reflex delay not elapsed)");

        // 8 more ticks (1.0 s total): the 0.5 s reflex has elapsed, so the pilot is
        // evading - well before the full 2 s tactical reaction time. This pins the
        // per-kind scaling: a 1-3 s delay on an inbound missile would be hundreds of
        // metres of fly-out.
        for (var i = 0; i < 8; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Evade,
            "The pilot should have evaded after the short reflex delay");
    }

    [Fact]
    public void A_Missile_Destroyed_During_The_Reaction_Window_Is_Not_Evaded()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek, // N5: cued while live, so the window tests are real
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the 0.5 s evade reflex is still counting down.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);

        // The missile is destroyed (e.g. by a countermeasure or a friendly shoot-down)
        // during the reaction window.
        m.State = MissileState.Dead;

        // 20 more ticks: the gate expires and the pending evade is re-validated. Since the
        // missile is dead, the evade is NOT applied (the pilot does not evade a ghost).
        for (var i = 0; i < 20; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Evade,
            "The pilot should not evade a missile that was destroyed during the reaction window");
    }

    // --- The gate over the SAM break-away -----------------------------------------------

    [Fact]
    public void No_Sam_Break_When_The_Site_Stops_Tracking_During_The_Reaction_Window()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        // The aircraft is 5 km east and 5 km north of the site (inside the 25 km launch
        // envelope), well clear of the map edge (so the map-boundary override does not
        // interfere with the afterburner assertion).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 5_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        // The site's fire-control radar holds a track on the aircraft -> the RWR alerts.
        site.Contacts.Add(ContactOn(a, site.Position));
        ew.Update(sim);
        Assert.True(ew.GroundRwrAlert, "Precondition: the RWR should alert on the tracking SAM site");

        // 2 ticks (0.2 s): the 0.7 s SAM-break reflex (35% of 2 s) is still counting down,
        // so the pilot is not breaking away. (Driving pilot.Update directly skips the sim's
        // sensor + EW steps, so we run them manually each tick to keep the RWR picture
        // current.)
        for (var i = 0; i < 2; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not have broken away yet (reflex delay not elapsed)");

        // The site stops tracking (the RWR goes quiet).
        site.Contacts.Clear();
        sim.BumpSensorGeneration();
        ew.Update(sim);
        Assert.False(ew.GroundRwrAlert, "Precondition: the RWR should be quiet now");

        // 20 more ticks: the gate expires and the pending SAM break is re-validated. Since
        // the site stopped tracking, the break is NOT applied.
        for (var i = 0; i < 20; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not break away from a site that stopped tracking");
    }

    [Fact]
    public void A_Tracking_Sam_Is_Broken_Away_From_After_The_Short_Reflex_Delay()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 5_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        site.Contacts.Add(ContactOn(a, site.Position));

        // 2 ticks (0.2 s): the 0.7 s SAM reflex has not elapsed -> no break-away yet.
        for (var i = 0; i < 2; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not have broken away yet (reflex delay not elapsed)");

        // 10 more ticks (1.2 s total): the 0.7 s reflex has elapsed -> break-away (afterburner).
        for (var i = 0; i < 10; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.True(a.Afterburner, "The pilot should break away once the SAM reflex delay elapsed");
    }

    // --- Gate scope and priority ---------------------------------------------------------

    [Fact]
    public void Continuous_Terrain_Safety_Is_Not_Gated_By_The_Reaction_Time()
    {
        var sim = NewSim();
        // Low (300 m AGL over flat terrain) and sinking: the terrain-avoidance pull-up must
        // fire on the first tick, even with the longest reaction time - safety is not a
        // decision and must never wait for the gate.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300));
        a.ClimbRate = -30;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 3.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.True(pilot.ClimbCommand >= 200,
            $"Expected an immediate terrain pull-up, got ClimbCommand {pilot.ClimbCommand:F0}");
        Assert.True(a.Afterburner, "Expected afterburners during the terrain pull-up");
    }

    [Fact]
    public void A_Pending_Evade_Preempts_A_Pending_Tactical_Decision()
    {
        var sim = NewSim();
        // Fuel 100 kg is far below bingo (~464 kg at this distance), so the pilot arms an
        // RTB decision (priority 2) on the first tick.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 100);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Rtb,
            "The RTB decision should be held by the reaction gate, not applied instantly");

        // A missile appears while the RTB is still pending: the evade is more urgent and
        // must replace it (an inbound missile outranks a fuel decision). Seeker active
        // (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // 10 ticks (1.0 s): the 0.5 s evade reflex has elapsed and the evade applied - the
        // pilot is evading, not returning to base (the RTB would have applied at 2.0 s).
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Evade,
            $"Expected the pending evade to preempt the pending RTB, got state {pilot.State}");
    }

    [Fact]
    public void A_Gated_Maneuver_Starts_After_The_Reaction_Delay()
    {
        var sim = NewSim();
        // The gun keeps the leader out of C1's weapons-dry RTB: the decision under test is
        // the combat spread's, not a competing return-home decision on the same gate.
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(19_500, 20_000, 8_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 23_000, 8_000)); // 3 km ahead
        sim.Aircraft.Add(leader);
        sim.Aircraft.Add(wingman);
        sim.Aircraft.Add(target);

        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader);
        sq.Members.Add(wingman); // a live mate: the pre-engagement combat spread applies
        var pilot = new Pilot { Aircraft = leader, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);

        leader.Contacts.Add(ContactOn(target, leader.Pos));
        wingman.Contacts.Add(ContactOn(target, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // First tick: the merge begins (WVR rising edge) with a live mate, so a combat
        // spread is decided - but it is a discrete decision, held for the full reaction
        // time (2 s), not started instantly.
        pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        // 15 more ticks (1.6 s): still inside the reaction window -> still no maneuver.
        for (var i = 0; i < 15; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        // 10 more ticks (2.6 s total): the gate has expired and the maneuver started.
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver);
    }

    // --- G-LOC (T3.1a): the pilot's physiological g-limit ---------------------------
    //
    // A pilot held above their (skill-scaled) G-LOC threshold blacks out: sustained
    // over-threshold load for 5 s takes them out, and while unconscious they fly level
    // flight only (no tactics, no reaction gate, no safety overrides) until the load has
    // been comfortably low for the recovery time. The tests drive the aircraft's bank
    // directly (the load factor is 1/cos(bank)) and step the pilot without physics, so
    // they pin the pilot's physiology in isolation.

    /// <summary>A standard single-aircraft test battle with a pilot on an Engage order.</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) NewGlocBattle(double skill = 0.5)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: skill);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, a, pilot);
    }

    /// <summary>
    /// Run <paramref name="ticks"/> pilot steps, forcing the aircraft to a coordinated-turn
    /// bank producing <paramref name="loadG"/> g before each step (the harness holds the
    /// load; the pilot's own commands do not change it while physics is not running).
    /// </summary>
    private static void HoldLoad(BattleSimulation sim, Aircraft a, Pilot pilot, int ticks, double loadG)
    {
        for (var i = 0; i < ticks; i++)
        {
            a.Bank = loadG > 1.0 ? Math.Acos(1.0 / loadG) : 0.0;
            pilot.Update(sim, 0.1);
        }
    }

    [Fact]
    public void A_Pilot_Held_At_9G_Blacks_Out()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g, recovery 3.0 s
        Assert.Equal(8.0, pilot.GLocThreshold, 3);

        // 40 ticks (4 s) at 9 g: the 5 s blackout exposure has not accumulated.
        HoldLoad(sim, a, pilot, 40, 9.0);
        Assert.False(pilot.IsUnconscious, "4 s of 9 g is short of the 5 s blackout exposure");

        // 15 more ticks (5.5 s total): the pilot has blacked out and is out of control -
        // level flight only (hands off the controls).
        HoldLoad(sim, a, pilot, 15, 9.0);
        Assert.True(pilot.IsUnconscious, "5.5 s of sustained 9 g must black the pilot out");
        Assert.Equal(0.0, pilot.TurnCommand);
        Assert.Equal(0.0, pilot.ClimbCommand);
        Assert.Equal(0.0, pilot.RollCommand);

        // Still pulling (9 g is above the 4 g recovery load): the pilot stays out.
        HoldLoad(sim, a, pilot, 20, 9.0);
        Assert.True(pilot.IsUnconscious, "A pilot still pulling above the recovery load cannot wake");

        // Released to wings level: 2 s of comfortable load is short of the 3 s recovery.
        HoldLoad(sim, a, pilot, 20, 1.0);
        Assert.True(pilot.IsUnconscious, "Recovery needs the full recovery time at comfortable load");

        // 1.5 s more (3.5 s total): the pilot regains consciousness.
        HoldLoad(sim, a, pilot, 15, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");

        // The blackout and the recovery are logged.
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Info && e.Message.Contains("blacks out"));
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Info && e.Message.Contains("regains consciousness"));
    }

    [Fact]
    public void Below_The_Gloc_Threshold_The_Pilot_Stays_Awake()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g
        // 20 s of 6 g (a hard but tolerable turn): below the threshold, so no exposure
        // accumulates and the pilot never blacks out.
        HoldLoad(sim, a, pilot, 200, 6.0);
        Assert.False(pilot.IsUnconscious, "6 g is below the 8 g threshold; the pilot must stay conscious");
    }

    [Fact]
    public void The_Gloc_Threshold_Spans_The_Untrained_Range_7_To_9()
    {
        var (sim1, a1, pilot1) = NewGlocBattle(skill: 1.0);
        var (sim0, a0, pilot0) = NewGlocBattle(skill: 0.0);
        var (simHalf, aHalf, pilotHalf) = NewGlocBattle(skill: 0.5);
        // A top-skill pilot tolerates 9 g; a poor one blacks out at 7 g; the default 0.5
        // sits in between at 8 g.
        Assert.Equal(9.0, pilot1.GLocThreshold, 3);
        Assert.Equal(7.0, pilot0.GLocThreshold, 3);
        Assert.Equal(8.0, pilotHalf.GLocThreshold, 3);

        // 5.5 s of 7.5 g: over the poor pilot's 7 g threshold (blackout), under the
        // top-skill pilot's 9 g threshold (awake).
        HoldLoad(sim1, a1, pilot1, 55, 7.5);
        Assert.False(pilot1.IsUnconscious, "7.5 g is below the top-skill pilot's 9 g threshold");
        HoldLoad(sim0, a0, pilot0, 55, 7.5);
        Assert.True(pilot0.IsUnconscious, "7.5 g is above the poor pilot's 7 g threshold");
    }

    [Fact]
    public void Gloc_Exposure_Decays_When_The_Load_Drops()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g
        // 3 s of 9 g (exposure 3 s - short of the 5 s blackout), then 10 s of wings level
        // (the exposure decays to ~0), then another 3 s of 9 g: the decayed exposure plus
        // the new 3 s is still short of 5 s, so the pilot stays awake. Without the decay
        // the accumulated 6 s would have blacked them out.
        HoldLoad(sim, a, pilot, 30, 9.0);
        HoldLoad(sim, a, pilot, 100, 1.0);
        HoldLoad(sim, a, pilot, 30, 9.0);
        Assert.False(pilot.IsUnconscious, "Decayed exposure must not re-trigger the blackout");
    }

    [Fact]
    public void Recovery_Restarts_If_The_Pilot_Pulls_Up_Again()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // recovery 3.0 s at < 4 g
        HoldLoad(sim, a, pilot, 55, 9.0); // blacked out (5.5 s of 9 g)
        Assert.True(pilot.IsUnconscious);

        // 2 s of comfortable load (recovery 2.0 < 3.0), then a pull to 5 g (above the
        // 4 g recovery load): the recovery restarts from zero.
        HoldLoad(sim, a, pilot, 20, 1.0);
        Assert.True(pilot.IsUnconscious, "2 s of comfortable load is short of the 3 s recovery");
        HoldLoad(sim, a, pilot, 10, 5.0); // pulling up again
        HoldLoad(sim, a, pilot, 20, 1.0); // 2 s more - without the reset this would have recovered
        Assert.True(pilot.IsUnconscious, "Pulling up again must restart the recovery");
    }

    [Fact]
    public void An_Unconscious_Pilot_Flies_Level_And_Does_Not_React()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5);
        // A live enemy missile inbound from 1 km ahead (inside the MAW band) - seeker
        // active (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // 5 ticks (0.5 s): the default pilot (ReactionTime 0) reacts immediately and is
        // evading - and the pull blacks them out.
        HoldLoad(sim, a, pilot, 5, 9.0);
        Assert.Equal(PilotState.Evade, pilot.State);
        HoldLoad(sim, a, pilot, 50, 9.0); // 5.5 s total at 9 g
        Assert.True(pilot.IsUnconscious);

        // Out of control: even though the missile is still inbound and the pilot is in
        // Evade, the commands are level flight (an unconscious pilot does not evade).
        for (var i = 0; i < 20; i++)
        {
            HoldLoad(sim, a, pilot, 1, 9.0);
            Assert.Equal(0.0, pilot.TurnCommand);
            Assert.Equal(0.0, pilot.ClimbCommand);
        }

        // Released to wings level: the pilot wakes after the 3 s recovery, is still in
        // Evade (the state was intact through the blackout), and resumes the evasion
        // (a non-level command) - the pending plan is not lost.
        HoldLoad(sim, a, pilot, 35, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.True(pilot.TurnCommand != 0.0 || pilot.ClimbCommand != 0.0,
            "The recovered pilot must resume the evasion, not keep flying level");
    }

    [Fact]
    public void The_Gloc_Is_Deterministic()
    {
        // Two identical battles (same seed): the blackout/recovery timeline must be
        // identical - the G-LOC model is a pure function of state (no RNG).
        var (simA, aA, pilotA) = NewGlocBattle(skill: 0.5);
        var (simB, aB, pilotB) = NewGlocBattle(skill: 0.5);
        // 6 s of 9 g (blackout at 5 s), 10 s of wings level (recovery at 3 s), 6 s of
        // 9 g again (re-blackout at 5 s) - a timeline with all three transitions.
        var loads = new[] {
            Enumerable.Repeat(9.0, 60).ToArray(),
            Enumerable.Repeat(1.0, 100).ToArray(),
            Enumerable.Repeat(9.0, 60).ToArray(),
        }.SelectMany(l => l).ToArray();
        var timelineA = new List<bool>();
        var timelineB = new List<bool>();
        for (var i = 0; i < loads.Length; i++)
        {
            var g = loads[i];
            aA.Bank = g > 1.0 ? Math.Acos(1.0 / g) : 0.0;
            aB.Bank = g > 1.0 ? Math.Acos(1.0 / g) : 0.0;
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            timelineA.Add(pilotA.IsUnconscious);
            timelineB.Add(pilotB.IsUnconscious);
        }
        Assert.Contains(true, timelineA); // sanity: the pattern does black the pilot out
        Assert.Contains(false, timelineA.Skip(60)); // ...and the pilot recovers (and re-blacks-out)
        Assert.Equal(timelineA, timelineB);
    }

    // --- SA (T3.1b): situational awareness under workload -----------------------------
    //
    // A pilot who has been evading inbound missiles loses the picture: their situational
    // awareness (SA) decays, and they react more slowly. High workload (an inbound
    // missile being evaded) decays SA fully over 45 s; when the threat is gone it
    // recovers over 15 s. (The sustained-G cost of hard turns is the G-LOC model's; SA
    // is the cognitive cost of threat overload.) The effect on the reaction gate (T1.4)
    // is per-kind: trained reflexes degrade mildly (x1.5 at zero SA), deliberate
    // decisions more strongly (x2). At full SA the delays are exactly the T1.4 values.
    // The SA dynamics tests drive the workload through real states (an inbound missile);
    // the delay-formula tests set SA directly.

    /// <summary>A standard single-aircraft test battle with a pilot on an Engage order.</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) NewSaBattle(double reactionTime = 0.0)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = reactionTime };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, a, pilot);
    }

    /// <summary>
    /// A live enemy missile inbound from 1 km ahead (inside the MAW band) - seeker active
    /// (N5: the MAW cues a seeker-active missile only).
    /// </summary>
    private static Missile NewInboundMissile(BattleSimulation sim, Aircraft a) => new(sim.NextId())
    {
        Type = MissileTypes.Ir,
        LauncherId = 999,
        Faction = Faction.Red,
        TargetId = a.Id,
        Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east
        Vel = new Vec3(-100, 0, 0),
        State = MissileState.Seek,
    };

    [Fact]
    public void Situational_Awareness_Decays_Under_High_Workload_And_Recovers_At_Low()
    {
        var (sim, a, pilot) = NewSaBattle();
        // 10 s of low workload (engaging, no threat, no maneuver): SA stays full.
        for (var i = 0; i < 100; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);

        // A live inbound missile: the pilot evades (high workload) for 46 s - SA fully
        // decays. (46 s, not 45: the workload is sampled at the top of the tick, so the
        // first tick of the evade still counts the previous state's low workload.)
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        for (var i = 0; i < 460; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(0.0, pilot.SituationalAwareness, 3);

        // The missile is destroyed: the pilot reforms (low workload) and recovers in 15 s.
        // (16 s, not 15: the first tick of the reform still counts the evade's high
        // workload, so a full 15 s of recovery needs one extra tick.)
        m.State = MissileState.Dead;
        for (var i = 0; i < 160; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);
    }

    [Fact]
    public void A_Fresh_Pilot_Keeps_The_T14_Reaction_Delays()
    {
        var (_, _, pilot) = NewSaBattle(reactionTime: 2.0);
        pilot.SituationalAwareness = 1.0; // full SA: the T1.4 behaviour, unchanged
        Assert.Equal(0.5, pilot.ReactionDelay(PendingKind.Evade), 3);     // 25% reflex
        Assert.Equal(0.7, pilot.ReactionDelay(PendingKind.SamBreak), 3);  // 35% reflex
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.Rtb), 3);       // full (deliberate)
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.EnterAttack), 3);
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.Maneuver), 3);
    }

    [Fact]
    public void A_Fatigued_Pilot_Reacts_More_Slowly_And_Reflexes_Degrade_Less_Than_Deliberate_Decisions()
    {
        var (_, _, pilot) = NewSaBattle(reactionTime: 2.0);
        pilot.SituationalAwareness = 0.0; // fully degraded (45 s of sustained high workload)
        // Trained reflexes degrade mildly (x1.5): the missile-break reflex goes 0.5 s -> 0.75 s,
        // the SAM break 0.7 s -> 1.05 s.
        Assert.Equal(0.75, pilot.ReactionDelay(PendingKind.Evade), 3);
        Assert.Equal(1.05, pilot.ReactionDelay(PendingKind.SamBreak), 3);
        // Deliberate decisions degrade more strongly (x2): a 2 s decision takes 4 s.
        Assert.Equal(4.0, pilot.ReactionDelay(PendingKind.Rtb), 3);
        Assert.Equal(4.0, pilot.ReactionDelay(PendingKind.Maneuver), 3);
        // The reflex stays far faster than the deliberate decision, even at zero SA - the
        // per-kind extension (not a single scaled number).
        Assert.True(pilot.ReactionDelay(PendingKind.Evade) < pilot.ReactionDelay(PendingKind.Rtb) / 4,
            "A fatigued pilot's reflex must stay much faster than their deliberate decisions");
    }

    [Fact]
    public void A_Fatigued_Pilot_Takes_Longer_To_Make_A_Deliberate_Decision_End_To_End()
    {
        // End to end, through the reaction gate: the same RTB trigger takes nearly twice
        // as long for a fatigued pilot (degraded SA) as for a fresh one.
        var (sim, a, pilot) = NewSaBattle(reactionTime: 2.0);
        // Fatigue: 30 s of high workload (evading an inbound missile) degrades SA to ~0.35.
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        for (var i = 0; i < 300; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.SituationalAwareness < 0.5, "SA must still be degraded");

        // The missile dies and the fuel is far below bingo: the pilot exits the evade and
        // the RTB decision arms with the fatigued delay (2 s x ~1.66 ~ 3.3 s, +/-15% skill
        // variance -> 2.8-3.8 s - a fresh pilot's 2 s base, +/-15% -> 1.7-2.3 s; the bands do
        // not overlap), so the RTB has not applied at 2.5 s (the fatigued delay alone is
        // >= 2.8 s) ...
        m.State = MissileState.Dead;
        a.Fuel = 100;
        for (var i = 0; i < 25; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Rtb,
            "A fatigued pilot must not RTB on the fresh 2 s delay");
        // ... but has by 5.0 s (the fatigued delay, at most ~3.8 s, has elapsed).
        for (var i = 0; i < 25; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Rtb,
            "The RTB should have applied once the fatigued delay elapsed");
    }

    [Fact]
    public void An_Unconscious_Pilot_Sa_Recovers_While_Out()
    {
        // A pilot who blacks out (G-LOC) is out of control - not working - so their SA
        // recovers while they are out, instead of staying degraded.
        var (sim, a, pilot) = NewSaBattle();
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        // 5.5 s of 9 g while evading (high workload): SA decays 1 -> ~0.88 over the 5.4 s
        // of conscious work, and the pilot blacks out at 5 s (sustained over-threshold
        // load) and stays out (still pulling). (Short enough that the SA has not yet had
        // time to recover while the pilot is out - recovery takes 15 s.)
        HoldLoad(sim, a, pilot, 55, 9.0);
        Assert.True(pilot.IsUnconscious);
        var saWhileOut = pilot.SituationalAwareness;
        Assert.True(saWhileOut < 1.0, "SA must have degraded under the sustained workload");

        // The missile dies and the load drops to 1 g: the pilot wakes after the 3 s
        // recovery (at skill 0.5) - and their SA has risen while they were out.
        m.State = MissileState.Dead;
        HoldLoad(sim, a, pilot, 40, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");
        var saAtWake = pilot.SituationalAwareness;
        Assert.True(saAtWake > saWhileOut,
            "SA must recover while the pilot is unconscious (an out-of-control pilot is not working)");

        // ... and finishes recovering at low workload.
        HoldLoad(sim, a, pilot, 120, 1.0);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);
    }

    [Fact]
    public void The_Sa_Is_Deterministic()
    {
        // Two identical battles (same seed, same missile timeline): the SA trajectory and
        // the state timeline must be identical - the SA model is a pure function of the
        // workload history (no RNG).
        var (simA, aA, pilotA) = NewSaBattle();
        var (simB, aB, pilotB) = NewSaBattle();
        var mA = NewInboundMissile(simA, aA);
        simA.Missiles.Add(mA);
        var mB = NewInboundMissile(simB, aB);
        simB.Missiles.Add(mB);

        var saA = new List<double>();
        var saB = new List<double>();
        var statesA = new List<PilotState>();
        var statesB = new List<PilotState>();
        for (var i = 0; i < 400; i++)
        {
            if (i == 300)
            {
                mA.State = MissileState.Dead;
                mB.State = MissileState.Dead;
            }
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            saA.Add(pilotA.SituationalAwareness);
            saB.Add(pilotB.SituationalAwareness);
            statesA.Add(pilotA.State);
            statesB.Add(pilotB.State);
        }
        Assert.True(saA.Min() < 0.5, "The sustained workload must really degrade SA");
        Assert.Equal(saA, saB);
        Assert.Equal(statesA, statesB);
    }

    // --- Reaction variance (T3.1c): a poor pilot is slow *and* inconsistent ---------
    //
    // A poor pilot's reaction time varies from decision to decision: up to +/-30% on a
    // deliberate decision, +/-15% on a trained reflex (at skill 0); the spread shrinks
    // linearly to zero at skill 1 (a top-skill pilot is exactly on time). The draw comes
    // from the battle RNG, so the battle stays deterministic (same seed => same draws).

    [Fact]
    public void A_Poor_Pilots_Reaction_Time_Varies_But_A_Top_Skill_Pilots_Does_Not()
    {
        var (sim, a, pilot) = NewSaBattle(reactionTime: 2.0);

        // A skill-0 pilot (full variance): 200 draws on a deliberate decision stay within
        // the +/-30% band and really spread; a trained reflex stays within the +/-15% band
        // and spreads less.
        a.Skill = 0.0;
        var dMin = double.MaxValue;
        var dMax = 0.0;
        var rMin = double.MaxValue;
        var rMax = 0.0;
        for (var i = 0; i < 200; i++)
        {
            var d = pilot.ReactionVariance(sim, PendingKind.Rtb);
            var r = pilot.ReactionVariance(sim, PendingKind.Evade);
            dMin = Math.Min(dMin, d);
            dMax = Math.Max(dMax, d);
            rMin = Math.Min(rMin, r);
            rMax = Math.Max(rMax, r);
        }
        Assert.InRange(dMin, 0.7 - 1e-9, 1.3 + 1e-9);
        Assert.InRange(dMax, 0.7 - 1e-9, 1.3 + 1e-9);
        Assert.True(dMax - dMin > 0.4,
            $"a poor pilot's deliberate reaction time must vary (observed {dMin:F3}..{dMax:F3})");
        Assert.InRange(rMin, 0.85 - 1e-9, 1.15 + 1e-9);
        Assert.InRange(rMax, 0.85 - 1e-9, 1.15 + 1e-9);
        Assert.True(rMax - rMin > 0.1,
            $"a poor pilot's reflex must vary too (observed {rMin:F3}..{rMax:F3})");
        Assert.True(rMax - rMin < dMax - dMin, "trained reflexes vary less than deliberate decisions");

        // A top-skill pilot: exactly on time, every time (no variance, no draw).
        a.Skill = 1.0;
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(1.0, pilot.ReactionVariance(sim, PendingKind.Rtb), 9);
            Assert.Equal(1.0, pilot.ReactionVariance(sim, PendingKind.Evade), 9);
        }
    }

    [Fact]
    public void The_Reaction_Variance_Is_Deterministic()
    {
        // Two identical battles (same seed, same missile timeline, a non-zero reaction
        // time so the gate really draws): the variance draws come from the battle RNG,
        // so the state trajectory must be identical across runs.
        var (simA, aA, pilotA) = NewSaBattle(reactionTime: 2.0);
        var (simB, aB, pilotB) = NewSaBattle(reactionTime: 2.0);
        var mA = NewInboundMissile(simA, aA);
        simA.Missiles.Add(mA);
        var mB = NewInboundMissile(simB, aB);
        simB.Missiles.Add(mB);

        var statesA = new List<PilotState>();
        var statesB = new List<PilotState>();
        for (var i = 0; i < 400; i++)
        {
            if (i == 300)
            {
                mA.State = MissileState.Dead;
                mB.State = MissileState.Dead;
            }
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            statesA.Add(pilotA.State);
            statesB.Add(pilotB.State);
        }
        Assert.Contains(PilotState.Evade, statesA); // sanity: the gate must have been exercised
        Assert.Equal(statesA, statesB);
    }

}
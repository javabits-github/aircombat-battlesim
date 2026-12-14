using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// M1 - the manual-flight seam (frontend-shared-core section M1): a jet under player control
/// flies on the player's commands through the same flight model and the same honest
/// weapon gates as an AI jet, while the AI state machine and its collaborators stay
/// silent on it. These tests pin the seam's contract:
///  - the flight commands (turn / climb / roll / throttle / afterburner) ride the
///    channels the AI's commands ride - the jet flies the identical physics path;
///  - the AI never touches a manual jet (no auto-launches, no evasion stealing the
///    stick, no state-machine transitions, no radio) and takes over / releases cleanly;
///  - the weapon / countermeasure / selection commands fire through the same gates the
///    AI's shots use - outside the envelope or off the jet's own picture, nothing fires;
///  - every player-intent channel (flight, weapons, countermeasures, wingman orders)
///    lands in the battle's input log, and a session with a player jet replays from
///    that log byte-for-byte (the determinism contract, extended to manual play).
/// </summary>
public class ManualFlightTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>
    /// A one-jet synthetic battle: the jet, its pilot, and its squadron, with an EW suite
    /// (the countermeasure channel reads it). The jet flies AI-driven until a test takes
    /// the stick.
    /// </summary>
    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Squadron sq) ManualPair(
        Faction faction = Faction.Blue, Loadout? loadout = null, Vec3? pos = null)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, faction, pos ?? new Vec3(0, 0, 8_000), loadout ?? new Loadout());
        sim.Aircraft.Add(a);
        // Record the starting strength now (the fixture's own jet): a one-sided battle
        // must not end on tick one - the faction that never fielded a jet can never be
        // "wiped out". Foes a test adds later still fly; the battle simply never ends
        // on their account (each test's assertions are per-tick, not outcome-based).
        sim.RecordStartingAircraft();
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
        var sq = new Squadron { Name = faction + "Sq", Faction = faction };
        sq.Members.Add(a);
        sim.Squadrons.Add(sq);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        return (sim, pilot, a, sq);
    }

    private static BattleSimulation SkirmishBattle(int seed) =>
        Scenarios.Skirmish(TestData.Fencer(), seed)
            .WithMissileCatalog(TestData.MissileCatalog())
            .Build();

    // --- The flight seam -----------------------------------------------------------------

    [Fact]
    public void Manual_Inputs_Fly_The_Jet_Through_The_Same_Flight_Model()
    {
        var (sim, pilot, a, _) = ManualPair();
        pilot.Manual = new ManualInput { Turn = 0.5, Climb = 10, Throttle = 1.0, Afterburner = true };
        for (var i = 0; i < 50; i++) sim.Tick(Tick); // 5 s of player flying

        // The commands ride the AI's channels - the flight model (weather, terrain,
        // stall, fuel) flies the jet exactly as it flies an AI jet.
        Assert.True(a.Heading > 0.1, "the right-turn command should yaw the jet right");
        Assert.True(a.Pos.Z > 8_000, "the climb command should raise the jet");
        Assert.True(a.Afterburner, "the afterburner command rides to the airframe");
        Assert.Equal(PilotState.Inbound, pilot.State); // the state machine never ran
    }

    [Fact]
    public void A_Manual_Jet_Never_Fires_On_Its_Own()
    {
        var (sim, pilot, a, _) = ManualPair(loadout: new Loadout().WithMissile(MissileTypes.Ir, 4));
        // 2.5 km dead ahead - inside the IR envelope; an AI jet here engages on its own.
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000));
        sim.Aircraft.Add(foe);
        pilot.Manual = new ManualInput { Throttle = 1.0 }; // hands off, level flight
        for (var i = 0; i < 100; i++) sim.Tick(Tick); // 10 s with a hostile in the envelope

        // No auto-launches, no SEAD / bomb side actions: the rack is untouched and the
        // state machine never moved (the AI's weapon employment stays silent).
        Assert.Equal(4, a.Loadout.Count(MissileTypes.Ir));
        Assert.Equal(PilotState.Inbound, pilot.State);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void Takeover_Supersedes_The_AIs_Commands()
    {
        var (sim, pilot, _, sq) = ManualPair();
        // 45° off the nose: the AI turns toward it - an observable AI command on the channel.
        var foe = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
        sim.Aircraft.Add(foe);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage, TargetId = foe.Id });

        var aiTicks = 0;
        while (pilot.State == PilotState.Inbound && aiTicks < 300) { sim.Tick(Tick); aiTicks++; }
        Assert.NotEqual(PilotState.Inbound, pilot.State); // the AI state machine ran
        var stateAtTakeover = pilot.State;

        pilot.Manual = new ManualInput { Turn = 0.0 }; // take the stick, wings level
        sim.Tick(Tick);

        // The manual value - not the AI's - rides the control channel, and the manual
        // path never transitions the state (the takeover supersedes the AI's work).
        Assert.Equal(0.0, pilot.TurnCommand);
        Assert.Equal(stateAtTakeover, pilot.State);
    }

    [Fact]
    public void Release_Hands_The_Jet_Back_To_The_AI()
    {
        var (sim, pilot, a, sq) = ManualPair(loadout: new Loadout().WithMissile(MissileTypes.Sarh, 2));
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000)); // 3 km dead ahead
        sim.Aircraft.Add(foe);

        pilot.Manual = new ManualInput { Throttle = 1.0 };
        for (var i = 0; i < 10; i++) sim.Tick(Tick);
        Assert.Equal(2, a.Loadout.Count(MissileTypes.Sarh)); // manual: no auto-fire

        // Hand the jet back: the AI adopts the ordered target and engages on its own.
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage, TargetId = foe.Id });
        pilot.Manual = null;
        for (var i = 0; i < 200; i++) sim.Tick(Tick);

        Assert.True(a.Loadout.Count(MissileTypes.Sarh) < 2,
            "the released jet should fly the AI again — and engage");
    }

    // --- The weapon / command seam ---------------------------------------------------------

    [Fact]
    public void Fire_Gun_Command_Fires_At_The_Selected_Contact()
    {
        var (sim, pilot, a, _) = ManualPair(loadout: new Loadout { GunAmmo = 100 });
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 1_000, 8_000)); // 1 km, dead ahead
        sim.Aircraft.Add(foe);
        pilot.Manual = new ManualInput();
        pilot.QueueCommand(ManualCommandKind.CycleTarget); // select the contact ...
        pilot.QueueCommand(ManualCommandKind.FireGun);     // ... then fire at it
        sim.Tick(Tick);

        Assert.Equal(foe.Id, pilot.SelectedTargetId);
        Assert.True(a.Loadout.GunAmmo < 100, "the gun should fire inside its envelope");
    }

    [Fact]
    public void Fox_Commands_Pick_The_Corresponding_Missile()
    {
        var (sim, pilot, a, _) = ManualPair(loadout: new Loadout()
            .WithMissile(MissileTypes.Ir, 2)
            .WithMissile(MissileTypes.Sarh, 2)
            .WithMissile(MissileTypes.Arh, 2));
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000)); // in every AAM envelope
        sim.Aircraft.Add(foe);
        pilot.Manual = new ManualInput();

        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        pilot.QueueCommand(ManualCommandKind.LaunchIr); // Fox 1 - the IR rack
        sim.Tick(Tick);
        Assert.Equal(1, a.Loadout.Count(MissileTypes.Ir));
        Assert.Equal(2, a.Loadout.Count(MissileTypes.Sarh)); // the Fox 1 command spent no SARH

        pilot.QueueCommand(ManualCommandKind.LaunchSarh); // Fox 2 - the SARH rack
        sim.Tick(Tick);
        Assert.Equal(1, a.Loadout.Count(MissileTypes.Sarh));

        pilot.QueueCommand(ManualCommandKind.LaunchArh); // Fox 3 - the ARH rack
        sim.Tick(Tick);
        Assert.Equal(1, a.Loadout.Count(MissileTypes.Arh));

        Assert.Contains(sim.Missiles, m => m.Type.Name == "IR");
        Assert.Contains(sim.Missiles, m => m.Type.Name == "SARH");
        Assert.Contains(sim.Missiles, m => m.Type.Name == "ARH");
    }

    [Fact]
    public void Cycle_Target_Advances_Through_The_Picture_In_A_Deterministic_Order()
    {
        var (sim, pilot, _, _) = ManualPair();
        var foe1 = NewAircraft(sim, Faction.Red, new Vec3(0, 2_000, 8_000)); // added first -> lower id
        var foe2 = NewAircraft(sim, Faction.Red, new Vec3(3_000, 0, 8_000));
        sim.Aircraft.Add(foe1);
        sim.Aircraft.Add(foe2);
        pilot.Manual = new ManualInput();

        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        sim.Tick(Tick);
        Assert.Equal(foe1.Id, pilot.SelectedTargetId); // nothing selected -> the first contact

        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        sim.Tick(Tick);
        Assert.Equal(foe2.Id, pilot.SelectedTargetId); // ascending target id ...

        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        sim.Tick(Tick);
        Assert.Equal(foe1.Id, pilot.SelectedTargetId); // ... and it wraps
    }

    [Fact]
    public void Countermeasure_Command_Bursts_The_Nearest_Inbound_Missile()
    {
        // The jet at 5 km, the shooter 2.5 km behind it (south, heading north): the
        // missile fires down the jet's tail - inside the IR's aspect gate.
        var (sim, pilot, a, _) = ManualPair(pos: new Vec3(0, 5_000, 8_000),
            loadout: new Loadout { Flares = 6 });
        var shooter = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 2));
        sim.Aircraft.Add(shooter);
        pilot.Manual = new ManualInput();

        // No missile inbound: the command is a no-op (nothing dispensed).
        pilot.QueueCommand(ManualCommandKind.DeployCountermeasures);
        sim.Tick(Tick);
        Assert.Equal(6, a.Loadout.Flares);

        // An IR missile inbound: the command bursts flares at it (the IR threat calls
        // for flares), through the same decoy model as the automatic deploy.
        Assert.True(sim.Weapons.TryLaunchMissile(shooter, ContactOn(a, shooter.Pos), MissileTypes.Ir));
        for (var i = 0; i < 10; i++) sim.Tick(Tick); // let it close (still outside the 1 km auto shell)
        var missile = Assert.Single(sim.Missiles);

        pilot.QueueCommand(ManualCommandKind.DeployCountermeasures);
        sim.Tick(Tick);
        Assert.Equal(3, a.Loadout.Flares); // one burst (BurstSize) went out

        if (!missile.Decoyed)
        {
            // The manual deploy has no one-burst-per-missile latch: a burst that did not
            // decoy can be retried (the automatic deploy's latch is untouched).
            pilot.QueueCommand(ManualCommandKind.DeployCountermeasures);
            sim.Tick(Tick);
            Assert.Equal(0, a.Loadout.Flares);
        }
    }

    [Fact]
    public void Commands_Fire_Only_On_The_Jets_Own_Picture()
    {
        // A 200 km battle: the foe at 100 km is beyond every sensor the jet carries
        // (radar 45 km, visual 6 km) - no contact, so no selection and no shot. The
        // seam adds no vision: the honest picture is the limit.
        var sim = NewSim(width: 200_000, depth: 200_000);
        var loadout = new Loadout { GunAmmo = 50 };
        loadout.WithMissile(MissileTypes.Ir, 2);
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), loadout);
        sim.Aircraft.Add(a);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });
        var sq = new Squadron { Name = "BlueSq", Faction = Faction.Blue };
        sq.Members.Add(a);
        sim.Squadrons.Add(sq);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 100_000, 8_000));
        sim.Aircraft.Add(foe);

        pilot.Manual = new ManualInput();
        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        pilot.QueueCommand(ManualCommandKind.LaunchIr);
        pilot.QueueCommand(ManualCommandKind.FireGun);
        sim.Tick(Tick);

        Assert.Null(pilot.SelectedTargetId);              // no contact -> nothing to select
        Assert.Equal(2, a.Loadout.Count(MissileTypes.Ir)); // no shot
        Assert.Equal(50, a.Loadout.GunAmmo);
        Assert.Empty(sim.Missiles);
    }

    // --- The input log ----------------------------------------------------------------------

    [Fact]
    public void The_Input_Log_Records_Every_Player_Channel()
    {
        var (sim, pilot, a, _) = ManualPair(loadout: new Loadout().WithMissile(MissileTypes.Ir, 2));
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 5_000, 8_000));
        sim.Aircraft.Add(foe);
        var foeSq = new Squadron { Name = "RedSq", Faction = Faction.Red };
        foeSq.Members.Add(foe);
        sim.Squadrons.Add(foeSq);

        // Tick 1: takeover - the flight snapshot records the jet under manual control.
        pilot.Manual = new ManualInput { Turn = 0.1 };
        sim.Tick(Tick);
        Assert.Single(sim.InputLog);
        Assert.Equal(1, sim.InputLog[0].Tick);
        var flight = Assert.Single(sim.InputLog[0].Flight);
        Assert.Equal(a.Id, flight.Aircraft);
        Assert.True(flight.Manual);
        Assert.Equal(0.1, flight.Turn);

        // Tick 2: a queued weapon command lands in the log (the intent is recorded even
        // when the gate declines the shot - the replay re-issues it either way).
        pilot.QueueCommand(ManualCommandKind.LaunchIr);
        sim.Tick(Tick);
        Assert.Equal(2, sim.InputLog.Count);
        Assert.Equal(ManualCommandKind.LaunchIr, Assert.Single(sim.InputLog[1].Commands).Kind);

        // Tick 3: a squadron order - the wingman-orders channel - lands in the log.
        foeSq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        sim.Tick(Tick);
        Assert.Equal(3, sim.InputLog.Count);
        var order = Assert.Single(sim.InputLog[2].Orders);
        Assert.Equal("RedSq", order.Squadron);
        Assert.Equal(Faction.Red, order.Faction);
        Assert.Equal(OrderKind.Engage, order.Kind);

        // Tick 4: release - an explicit off-record hands the jet back in a replay.
        pilot.Manual = null;
        sim.Tick(Tick);
        Assert.Equal(4, sim.InputLog.Count);
        Assert.False(Assert.Single(sim.InputLog[3].Flight).Manual);

        // Tick 5: nothing manual, nothing released -> the log stays quiet.
        sim.Tick(Tick);
        Assert.Equal(4, sim.InputLog.Count);
        Assert.Equal(5, sim.TickCount);
    }

    [Fact]
    public void An_AI_Driven_Battle_Logs_No_Inputs()
    {
        var (sim, _, _, sq) = ManualPair();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 20_000, 8_000));
        sim.Aircraft.Add(foe);
        var foeSq = new Squadron { Name = "RedSq", Faction = Faction.Red };
        foeSq.Members.Add(foe);
        sim.Squadrons.Add(foeSq);
        sim.AddPilot(new Pilot { Aircraft = foe, Squadron = foeSq });
        // Before the first tick: a scenario-style initial order - part of the scenario,
        // not session input (a replay rebuilds it).
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        for (var i = 0; i < 20; i++) sim.Tick(Tick);

        Assert.Empty(sim.InputLog); // every AI decision is the sim's own - no player intent
        Assert.Equal(20, sim.TickCount);
    }

    // --- The replay contract ------------------------------------------------------------------

    [Fact]
    public void A_Manual_Session_Replays_From_Its_Input_Log()
    {
        // Record: a skirmish battle where one Blue jet is flown by hand for part of the
        // session - taken over, flown, shot at, given a wingman order, and released -
        // while the rest of the fight is AI-driven.
        var recorded = SkirmishBattle(1234);
        var jet = recorded.Aircraft.First(x => x.Faction == Faction.Blue);
        var pilot = recorded.GetPilot(jet.Id)!;
        var redSq = recorded.Squadrons.First(s => s.Faction == Faction.Red);

        for (var t = 1; t <= 120 && !recorded.BattleOver; t++)
        {
            if (t == 1)
                pilot.Manual = new ManualInput { Turn = 0.3, Climb = 5, Throttle = 0.8, Afterburner = true };
            if (t == 10 && pilot.Manual is { } m)
            {
                m.Turn = -0.2; m.Climb = -3; m.Throttle = 1.0; m.Afterburner = false;
            }
            if (t == 12) pilot.QueueCommand(ManualCommandKind.CycleTarget);
            if (t == 14) pilot.QueueCommand(ManualCommandKind.LaunchIr);
            if (t == 20) redSq.SetOrder(recorded, new SquadronOrder { Kind = OrderKind.Engage });
            if (t == 30) pilot.Manual = null; // release: the jet is the AI's again
            recorded.Tick(Tick);
        }

        var log = recorded.InputLog.ToList();
        var fingerprint = BattleFingerprint.Of(recorded);
        Assert.NotEmpty(log);
        Assert.Contains(log, e => e.Orders.Count > 0);   // the order channel recorded
        Assert.Contains(log, e => e.Commands.Count > 0); // the weapon channel recorded

        // Replay: rebuild the same battle and feed the log back tick for tick.
        var replay = SkirmishBattle(1234);
        var next = 0;
        for (var t = 1; t <= 120 && !replay.BattleOver; t++)
        {
            while (next < log.Count && log[next].Tick == t)
            {
                replay.ApplyInputs(log[next]);
                next++;
            }
            replay.Tick(Tick);
        }

        // The recorded inputs rebuild the recorded battle, byte-for-byte - the
        // determinism contract extended to manual play.
        Assert.Equal(fingerprint, BattleFingerprint.Of(replay));

        // The replayed session re-records the same flight and command inputs (orders are
        // suppressed while re-applying - they are already in the file's log).
        Assert.Equal(log.Count, replay.InputLog.Count);
        for (var i = 0; i < log.Count; i++)
        {
            Assert.Equal(log[i].Tick, replay.InputLog[i].Tick);
            Assert.Equal(log[i].Flight, replay.InputLog[i].Flight);
            Assert.Equal(log[i].Commands, replay.InputLog[i].Commands);
            Assert.Empty(replay.InputLog[i].Orders);
        }
    }
}
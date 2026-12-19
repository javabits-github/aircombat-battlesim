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
/// Tests for the pilot's radio step (<see cref="PilotRadio"/>): the right call is raised
/// for the right situation (bandit, contact with the clock bearing, missile inbound,
/// Fox N, weapons free / held, bingo, winchester, RTB), the bearing report follows the
/// sensor *estimate* (not truth), a steady state is silent, and a call fires on the
/// <i>applied</i> decision - not the detection. The phrase table itself is
/// <see cref="RadioTests"/>'s. Every test drives the pilot through its public surface.
/// </summary>

public class PilotRadioTests
{
    // --- Radio / communications --------------------------------------------------
    // The pilot talks over the tactical net. Honest sensing: every call describes only
    // what the pilot's own sensors + data link show (its contact picture) and its own
    // state. These pin that the right call is raised for the right situation, that the
    // bearing report follows the sensor *estimate* (not truth), and that a steady state
    // is silent.

    [Fact]
    public void A_New_Contact_Triggers_A_Bandit_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        var calls = RadioCalls(sim);
        Assert.Single(calls);
        Assert.Contains("Bandit", calls[0]);
    }

    [Fact]
    public void A_Second_New_Contact_Triggers_A_Contact_Call_With_Clock()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead
        var c = NewAircraft(sim, Faction.Red, new Vec3(30_000, 20_000, 8_000)); // 10 km to the right (3 o'clock)
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // only b initially
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is the first contact -> "Bandit bandit"
        Assert.Contains("Bandit", RadioCalls(sim)[^1]);

        // A second, distinct contact appears to the pilot's right.
        a.Contacts.Add(ContactOn(c, a.Pos));
        pilot.Update(sim, 0.1); // c is a later new contact -> "Contact at 3 o'clock"

        Assert.Contains(RadioCalls(sim), m => m.Contains("Contact at 3 o'clock"));
    }

    [Fact]
    public void Only_One_Pilot_In_The_Squadron_Calls_Out_A_Shared_Contact()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_200, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0); // wingman
        var c = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(b);
        var pilotA = new Pilot { Aircraft = a, Squadron = sq };
        var pilotB = new Pilot { Aircraft = b, Squadron = sq };
        sim.AddPilot(pilotA); sim.AddPilot(pilotB);

        // Both pilots see the same contact c (as if shared via the data link).
        a.Contacts.Add(ContactOn(c, a.Pos));
        b.Contacts.Add(ContactOn(c, b.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);

        // Only one pilot calls out the contact (squadron dedup), not both.
        var calls = RadioCalls(sim);
        Assert.Single(calls);
        Assert.Contains("Bandit", calls[0]);

        // The contact is not repeated on the next tick (it is already in the squadron's set).
        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);
        Assert.Single(RadioCalls(sim));
    }

    [Fact]
    public void An_Inbound_Missile_Triggers_A_MissileInbound_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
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

        pilot.Update(sim, 0.1);

        Assert.Contains(RadioCalls(sim), m => m.Contains("inbound"));
    }

    [Fact]
    public void Entering_Attack_Triggers_A_WeaponsFree_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        var contact = ContactOn(b, a.Pos); // 10 km ahead
        a.Contacts.Add(contact);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new -> "Bandit bandit"; out of envelope -> stays Engage
        Assert.Contains("Bandit", RadioCalls(sim)[^1]);

        // The contact closes into the IR envelope -> the pilot transitions to Attack.
        contact.EstimatedPosition = new Vec3(20_000, 22_500, 8_000); // 2.5 km ahead, in envelope (T4.3(b))
        pilot.Update(sim, 0.1);

        Assert.Contains(RadioCalls(sim), m => m.Contains("Weapons free"));
    }

    public static TheoryData<MissileType, int> FoxCalls => new()
    {
        { MissileTypes.Ir, 1 },
        { MissileTypes.Sarh, 2 },
        { MissileTypes.Arh, 3 },
    };

    [Theory]
    [MemberData(nameof(FoxCalls))]
    public void Launching_A_Missile_Triggers_The_Matching_Fox_Call(MissileType type, int fox)
    {
        var sim = NewSim();
        var loadout = new Loadout().WithMissile(type, 4);
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), loadout, heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000)); // 2.5 km ahead, in every AAM envelope (T4.3(b): the IR's aspect-scaled lock is 2.8 km)
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope -> Attack; the reaction starts at 0 -> launch

        Assert.Contains(RadioCalls(sim), m => m.Contains($"Fox {fox}"));
    }

    // --- The tactical-net calls, continued ---------------------------------------------

    [Fact]
    public void A_Fox_Call_Is_Made_In_Addition_To_The_Tactical_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        var contact = ContactOn(b, a.Pos); // 10 km ahead
        a.Contacts.Add(contact);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new -> "Bandit bandit"; out of envelope -> stays Engage

        // The contact closes into the IR envelope -> the pilot transitions to Attack and
        // launches on the same tick.
        contact.EstimatedPosition = new Vec3(20_000, 22_500, 8_000); // 2.5 km ahead, in envelope (T4.3(b))
        pilot.Update(sim, 0.1);

        // Both the "Weapons free" transition call and the "Fox 1" launch call are made -
        // the launch must not preempt the tactical call.
        var calls = RadioCalls(sim);
        Assert.Contains(calls, m => m.Contains("Weapons free"));
        Assert.Contains(calls, m => m.Contains("Fox 1"));
    }

    [Fact]
    public void A_Guns_Call_Is_Made_Once_Per_Gun_Attack_Not_Every_Tick()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 600), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead, in gun range
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // 1 km dead ahead, in the gun envelope
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // Drive the pilot directly (no physics step, so the geometry is fixed): the cannon
        // fires every tick, but "Guns guns guns" must be called only on the first.
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);

        var gunsCalls = RadioCalls(sim).Where(m => m.Contains("Guns")).ToList();
        Assert.True(gunsCalls.Count == 1,
            $"Expected exactly one 'Guns guns guns' call (one per gun-attack episode), but found {gunsCalls.Count}");
    }

    [Fact]
    public void Leaving_Attack_Triggers_A_WeaponsHeld_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead, in envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // contact in envelope -> Attack; b is new -> "Bandit bandit"
        Assert.Equal(PilotState.Attack, pilot.State);

        // The pilot loses the track -> Reform -> "Weapons held".
        a.Contacts.Clear();
        pilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Reform, pilot.State);

        Assert.Contains(RadioCalls(sim), m => m.Contains("Weapons held"));
    }

    [Fact]
    public void Low_Fuel_Triggers_A_Rtb_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 100); // < 400 reserve
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // low fuel -> Rtb

        Assert.Equal(PilotState.Rtb, pilot.State);
        Assert.Contains(RadioCalls(sim), m => m.Contains("RTB"));
    }

    [Fact]
    public void A_Bingo_Call_Is_Made_Once_When_Fuel_Drops_Below_The_Bingo_Level()
    {
        var sim = NewSim();
        // At the map center, ~24 km from the blue base: the distance-aware bingo is
        // ~468 kg (24000 m / 300 m/s * 0.85 kg/s + 400 reserve). Start above it.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 500);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Hold });

        pilot.Update(sim, 0.1); // fuel 500 > bingo -> no call
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Bingo"));

        a.Fuel = 300; // drop below the bingo level

        pilot.Update(sim, 0.1); // fuel 300 < bingo -> "Bingo fuel"
        pilot.Update(sim, 0.1); // still below -> latched, no repeat

        var bingoCalls = RadioCalls(sim).Where(m => m.Contains("Bingo")).ToList();
        Assert.True(bingoCalls.Count == 1,
            $"Expected exactly one 'Bingo fuel' call, but found {bingoCalls.Count}");
    }

    [Fact]
    public void A_Winchester_Call_Is_Made_Once_When_The_Last_Weapon_Is_Spent()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 1), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Hold }); // loiter, no target

        pilot.Update(sim, 0.1); // has 1 missile -> _hadWeaponsLastTick = true (no call: was null)
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Winchester"));

        a.Loadout.Consume(MissileTypes.Ir); // spend the last missile -> unarmed

        pilot.Update(sim, 0.1); // unarmed now, had weapons last tick -> "Winchester"
        pilot.Update(sim, 0.1); // unarmed, was unarmed -> no repeat

        var winchesterCalls = RadioCalls(sim).Where(m => m.Contains("Winchester")).ToList();
        Assert.True(winchesterCalls.Count == 1,
            $"Expected exactly one 'Winchester' call, but found {winchesterCalls.Count}");
    }

    [Fact]
    public void The_Radio_Call_Uses_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        // Facing north (heading 0), at the map center.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        sim.Aircraft.Add(a);
        // First contact: due north (12 o'clock) - just to mark that the pilot has seen a bandit.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000)); // 5 km ahead
        sim.Aircraft.Add(b);
        // Second contact: its *true* position is due west (9 o'clock), but the sensor
        // *estimate* is due east (3 o'clock) - the opposite of truth.
        var c = NewAircraft(sim, Faction.Red, new Vec3(15_000, 20_000, 8_000));
        sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // first contact, due north
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is the first contact -> "Bandit bandit"

        a.Contacts.Add(new Contact
        {
            TargetId = c.Id,
            EstimatedPosition = new Vec3(25_000, 20_000, 8_000), // due east (3 o'clock)
            EstimatedVelocity = Vec3.Zero,
            Range = 5_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        });
        pilot.Update(sim, 0.1); // c is a later new contact -> "Contact at 3 o'clock" (the estimate)

        // The bearing report must follow the *estimate* (3 o'clock), not the true position (9 o'clock).
        var calls = RadioCalls(sim);
        Assert.Contains(calls, m => m.Contains("3 o'clock"));
        Assert.DoesNotContain(calls, m => m.Contains("9 o'clock"));
    }

    [Fact]
    public void No_Radio_Call_When_Nothing_Changes()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new -> "Bandit bandit"
        Assert.Single(RadioCalls(sim));

        // The contact is already reported and the state is unchanged -> no new call.
        pilot.Update(sim, 0.1);
        Assert.Single(RadioCalls(sim));
    }

    // --- Radio timing on the applied decision ------------------------------------------

    [Fact]
    public void The_Inbound_Radio_Call_Fires_On_The_Applied_Evade_Not_The_Detection()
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
            State = MissileState.Seek, // N5: the MAW cues a seeker-active missile only
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the reflex delay has not elapsed. The pilot has not reacted, so
        // it is not in Evade and has not made the "inbound" call.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);
        Assert.DoesNotContain(RadioCalls(sim), msg => msg.Contains("inbound"));

        // 20 more ticks: the gate expires and the evade is applied. The pilot enters Evade
        // and makes the "inbound" call.
        for (var i = 0; i < 20; i++)
            pilot.Update(sim, 0.1);
        Assert.Contains(RadioCalls(sim), msg => msg.Contains("inbound"));
    }

}
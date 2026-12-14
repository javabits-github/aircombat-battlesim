using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for T4.3(c) - wipeout/attrition: damage degrades the sensor suite and the
/// weapons as well as g (the <c>EffectiveMaxG</c> precedent: linear ramps with a floor,
/// no per-type special cases), a jet hit by a missile that survives loses its launch
/// systems, and a badly damaged pilot aborts the mission (RTB) and lands - so attrition,
/// not just wipeout, can decide a battle. At full integrity every factor is 1.0 and the
/// pre-T4.3(c) behaviour is bit-for-bit unchanged; these tests pin the wounded regime.
/// </summary>
public class AttritionTests
{
    // --- The damage ramps (the EffectiveMaxG precedent) -----------------------------

    [Fact]
    public void The_Damage_Ramps_Hold_A_Half_Floor()
    {
        // The sensor suite and the gun degrade on the same linear ramp (0.5 + 0.5*I,
        // the EffectiveMaxG doctrine: systems degrade with integrity, never below a
        // floor while the jet flies); the missiles are binary (the launch controls
        // either work or they do not).
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(a);

        a.Integrity = 1.0;
        Assert.Equal(1.0, a.EffectiveSensorFactor, 9);
        Assert.Equal(20.0, a.EffectiveGunRate, 9); // the generic gun: 20 rounds/s
        Assert.True(a.MissilesServiceable);

        a.Integrity = 0.5;
        Assert.Equal(0.75, a.EffectiveSensorFactor, 9);
        Assert.Equal(15.0, a.EffectiveGunRate, 9); // 20 x (0.5 + 0.5x0.5)
        Assert.True(a.MissilesServiceable, "Exactly half integrity still flies the missiles");

        a.Integrity = 0.49;
        Assert.False(a.MissilesServiceable, "Below half integrity the launch systems are dead");

        a.Integrity = 0.0;
        Assert.Equal(0.5, a.EffectiveSensorFactor, 9); // the floor (the jet is destroyed at 0)
        Assert.Equal(10.0, a.EffectiveGunRate, 9);
    }

    // --- Sensor degradation ----------------------------------------------------------

    [Fact]
    public void Damaged_Radar_Loses_Reach_But_The_Eyes_Do_Not()
    {
        // A wounded jet's radar suite shrinks (0.5 + 0.5*I): at half integrity the
        // 20 km radar reaches 15 km, so the target at 17 km is lost - while the visual
        // contact at 3 km (the pilot's eyes, not damageable) stays. The healthy control
        // proves both targets were detectable to begin with.
        var (simH, obsH, radH, visH) = Pair();
        simH.Sensors.UpdateContacts();
        Assert.Contains(obsH.OwnContacts, c => c.TargetId == radH.Id);
        Assert.Contains(obsH.OwnContacts, c => c.TargetId == visH.Id);

        var (simD, obsD, radD, visD) = Pair();
        obsD.Integrity = 0.5; // the radar now reaches 15 km
        simD.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsD.OwnContacts, c => c.TargetId == radD.Id);
        Assert.Contains(obsD.OwnContacts, c => c.TargetId == visD.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft radarTarget, Aircraft visualTarget) Pair()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), model: ConvModel(radarRange: 20_000));
        var radarTarget = NewAircraft(sim, Faction.Red, new Vec3(17_000, 0, 8_000)); // radar-only range
        var visualTarget = NewAircraft(sim, Faction.Red, new Vec3(3_000, 0, 8_000)); // inside the 6 km visual range
        sim.Aircraft.Add(observer); sim.Aircraft.Add(radarTarget); sim.Aircraft.Add(visualTarget);
        return (sim, observer, radarTarget, visualTarget);
    }

    // --- Gun degradation -------------------------------------------------------------

    [Fact]
    public void Damaged_Gun_Fires_Slower()
    {
        // A jammed gun mount fires slower on the same damage ramp: at half integrity
        // the generic 20 rounds/s gun fires 15 - 1.5 rounds per 0.1 s tick, so the
        // first tick fires one round (the accumulator carries the fraction) instead
        // of two, on identical geometry.
        var sim = NewSim();
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        var wounded = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout(gunAmmo: 1_000));
        wounded.Integrity = 0.5;
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000));
        sim.Aircraft.Add(healthy); sim.Aircraft.Add(wounded); sim.Aircraft.Add(target);

        var contact = ContactOn(target, healthy.Pos, SensorType.Visual);
        sim.Weapons.FireGuns(healthy, contact, 0.1);
        Assert.Equal(2, sim.Bullets.Count); // 20 rounds/s x 0.1 s

        sim.Weapons.FireGuns(wounded, contact, 0.1);
        Assert.Equal(3, sim.Bullets.Count); // + 10 rounds/s x 0.1 s = 1 round
    }

    // --- Missile inoperability (the gate + the pilot agree) --------------------------

    [Fact]
    public void Wounded_Jet_Cannot_Launch_Missiles()
    {
        // A jet hit by a missile that survives takes its launch/arming systems with
        // it: below half integrity the gate refuses every missile - the tail-chase IR
        // shot the healthy launcher takes at 1 km and the head-on ARH shot at 5 km are
        // both refused (the gun still does, at a degraded rate - a separate test).
        var sim = NewSim();
        var ir = TestData.MissileCatalog().Find("AIM-9X")!;
        var arh = TestData.MissileCatalog().Find("AIM-120D")!;
        var wounded = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(ir, 4).WithMissile(arh, 4), heading: 0);
        wounded.Integrity = 0.49;
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(ir, 4).WithMissile(arh, 4), heading: 0);
        var tail = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: 0);
        var headOn = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(wounded); sim.Aircraft.Add(healthy);
        sim.Aircraft.Add(tail); sim.Aircraft.Add(headOn);

        Assert.False(sim.Weapons.TryLaunchMissile(wounded, ContactFlying(tail, wounded.Pos, 0.0), ir),
            "A wounded jet's IR launch must be refused");
        Assert.False(sim.Weapons.TryLaunchMissile(wounded, ContactFlying(headOn, wounded.Pos, Math.PI), arh),
            "A wounded jet's ARH launch must be refused");
        Assert.Empty(sim.Missiles);

        Assert.True(sim.Weapons.TryLaunchMissile(healthy, ContactFlying(tail, healthy.Pos, 0.0), ir));
        Assert.True(sim.Weapons.TryLaunchMissile(healthy, ContactFlying(headOn, healthy.Pos, Math.PI), arh));
        Assert.Equal(2, sim.Missiles.Count);
    }

    [Fact]
    public void Wounded_Pilot_Does_Not_Plan_The_Shot_The_Gate_Would_Refuse()
    {
        // The decision/gate agreement rule (as in T4.3(b)): the pilot's envelope
        // decision carries the same serviceability check, so a wounded jet does not
        // plan a shot the gate would refuse - it stays Engage with no missile and no
        // Fox 1. The healthy pilot on the same geometry fires (the pair's control).
        var (simW, pW, aW, bW) = PilotPair(wounded: true);
        aW.Contacts.Add(ContactFlying(bW, aW.Pos, 0.0));
        pW.Update(simW, 0.1);
        Assert.Equal(PilotState.Engage, pW.State);
        Assert.Empty(simW.Missiles);
        Assert.DoesNotContain(RadioCalls(simW), m => m.Contains("Fox 1"));

        var (simH, pH, aH, bH) = PilotPair(wounded: false);
        aH.Contacts.Add(ContactFlying(bH, aH.Pos, 0.0));
        pH.Update(simH, 0.1);
        Assert.Equal(PilotState.Attack, pH.State);
        Assert.Single(simH.Missiles);
    }

    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) PilotPair(bool wounded)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        if (wounded) a.Integrity = 0.49; // a glancing missile hit: below the launch line
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: 0);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, pilot, a, b);
    }

    // --- The damage abort (attrition's feed) -----------------------------------------

    [Fact]
    public void Badly_Damaged_Pilot_Aborts_The_Mission()
    {
        // A jet below the abort threshold (a missile hit that did not destroy it, or
        // sustained gun damage) ends the sortie: the pilot RTBs exactly like a fuel
        // emergency - same discrete decision, same reaction gate - and the event names
        // the cause (there is no "damaged" event kind, so it is general information).
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 2_000);
        a.Integrity = 0.34; // below the 0.35 abort threshold, fuel untouched
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Rtb, pilot.State);
        var basePos = sim.Area.BasePosition(Faction.Blue);
        Assert.Equal(basePos.X, pilot.TaskPoint.X, 3);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Info && e.Message.Contains("badly damaged") && e.Message.Contains("returning to base"));
    }

    [Fact]
    public void A_Glancing_Hit_Keeps_The_Pilot_Fighting()
    {
        // The abort threshold sits below the launch-systems line: a glancing missile
        // hit (0.35 <= I < 0.5) strips the missiles but leaves the jet fighting with
        // its gun - it does not abort. (0.34 aborts - the pair's other side.) The gun
        // is also what keeps the jet out of C1's weapons-dry RTB: the abort under test
        // is the *damage* trigger, not the weapons trigger.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300), fuel: 2_000);
        a.Integrity = 0.40;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.DoesNotContain(sim.Events, e => e.Message.Contains("badly damaged"));
    }

    [Fact]
    public void The_Damage_Abort_Survives_The_Reaction_Gate()
    {
        // A pilot with a real reaction time does not abort instantly: the decision is
        // held for the reaction window (the jet keeps its current plan meanwhile) and
        // re-validated on expiry - and the damage trigger is part of the re-validation
        // (integrity only falls, so the abort stays warranted; without it the pending
        // decision would be dropped on a fuel-healthy jet and the abort would never
        // apply).
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 2_000);
        a.Integrity = 0.30;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // the decision is armed, not yet applied
        Assert.NotEqual(PilotState.Rtb, pilot.State);

        for (var i = 0; i < 30; i++) pilot.Update(sim, 0.1); // 3 s > the 2 s reaction (+ variance)
        Assert.Equal(PilotState.Rtb, pilot.State);
    }

    // --- The attrition end condition --------------------------------------------------

    [Fact]
    public void Attrition_Decides_The_Battle_With_Zero_Kills()
    {
        // The mission-level end condition, attrition's way: the blue jet is badly
        // damaged, aborts (RTB), flies home and lands - a landed jet is safe but no
        // longer flying, so the faction's flying count reaches zero and the battle is
        // decided. No kill was needed: a wing that bleeds damage runs out of fighters
        // without a total wipeout. The gun keeps the abort attributable to the *damage*
        // trigger alone (C1: a weapons-dry jet RTBs regardless). The red jet exists so
        // the flying-count end is unambiguous; it never fires.
        var sim = NewSim();
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(4_000, 4_000, 500), new Loadout(gunAmmo: 300)); // at its base, low
        blue.Integrity = 0.34;
        var red = NewAircraft(sim, Faction.Red, new Vec3(30_000, 30_000, 8_000)); // pilotless: wings-level, harmless
        sim.Aircraft.Add(blue); sim.Aircraft.Add(red);
        sim.RecordStartingAircraft();
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(blue);
        var pilot = new Pilot { Aircraft = blue, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        for (var i = 0; i < 5_000 && !sim.BattleOver; i++)
            sim.Tick(0.1);

        Assert.True(sim.BattleOver, "The battle should end once the last blue jet is home");
        // C1 label fix: a landed jet is safe, not a loss - with a 0-0 kill exchange the
        // done side *stands down* instead of losing. The old rule labelled the standing
        // side the winner whenever the other side's jets had all landed.
        Assert.Equal("Blue stands down", sim.Result);
        Assert.True(blue.Landed, "The aborted jet lands at base (it made it home, not a loss)");
        Assert.True(blue.Alive, "A landed jet is still Alive");
        Assert.Equal(0, sim.Events.Count(e => e.Type == SimEventType.Kill));
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Landed);
        Assert.True(sim.Time < 1_000, "The attrition ending lands well inside the tick cap");
    }
}
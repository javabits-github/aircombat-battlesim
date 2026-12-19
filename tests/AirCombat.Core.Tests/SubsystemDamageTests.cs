using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// I1 (subsystem damage): the location model and the mission effects. A damaging hit
/// rolls a location (<see cref="Tuning.Subsystems"/>'s weights) and the struck subsystem
/// takes the same damage the structural channel does, on its own scale: the airframe
/// dies at <see cref="Aircraft.Integrity"/> &lt;= 0, a subsystem at its own &lt;= 0, where its
/// mission effect fires and the log names it (engine -> the jet glides, radar -> dark and
/// no radar-guided shots, controls/pilot -> the jet crashes). The engine-loss response
/// (glide-home vs eject) is the pilot's; the pilot-injury penalties (G/SA) are the
/// physiology layer's.
///
/// <para>The tests drive the model through its real surface: the damage path via
/// <c>WeaponsSystem</c>'s forwarders (the same calls the missile fuze makes), the pilot
/// effects via <see cref="Pilot.Update"/>, the degradation ramps via the aircraft's
/// effective factors. The in-flight SARH illumination coupling (a radar-dead launcher
/// strands its in-flight SARH missiles) is <c>MissileGuidance</c>'s pre-existing
/// <c>RadarOn</c> read - I1's part is making the flag dark, pinned below.</para>
/// </summary>
public class SubsystemDamageTests
{
    /// <summary>
    /// A test warhead with the shipped big radar missiles' shape (mirrors the private
    /// helper in <see cref="WeaponsLethalityTests"/>): a 15 m lethal radius inside a 25 m
    /// proximity fuze, so a 20 m fuse distance is a wound (0.5-0.9 damage), not a kill.
    /// </summary>
    private static MissileType LethalWarhead() => new()
    {
        Name = "TestLethal", FoxNumber = 3, IsRadarGuided = true,
        Speed = 1_000, MaxRange = 100_000, LaunchRange = 60_000, LockRange = 50_000,
        MaxAspect = 1.0, MaxTurnG = 40, Pk = 0.95, Proximity = 25, LethalRadius = 15,
        SeekerRange = 30_000, SeekerError = 8,
    };

    /// <summary>Register a pilot on <paramref name="a"/> with an Engage order.</summary>
    private static Pilot RegisterPilot(BattleSimulation sim, Aircraft a, double reactionTime = 0.0)
    {
        var sq = new Squadron { Name = "Test", Faction = a.Faction };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = reactionTime };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return pilot;
    }

    /// <summary>The four subsystem healths of an aircraft, as a tuple (order-stable).</summary>
    private static (double Engine, double Radar, double Controls, double Pilot) Health(Aircraft a) =>
        (a.Subsystems.Engine, a.Subsystems.Radar, a.Subsystems.FlightControls, a.Subsystems.Pilot);

    // --- The location model: accounting, coverage, determinism ------------------------

    [Fact]
    public void A_Wound_Hit_Damages_Structure_And_Exactly_One_Subsystem_Equally()
    {
        // The dual channel: a damaging hit (outside the lethal radius) drops the
        // airframe's Integrity by the wound amount AND drops the rolled subsystem by
        // the same amount - one hit, two channels, each on its own scale. No crossing
        // (the wound is <= 0.9 < 1.0), so no mission effect and no event: the jet is
        // wounded, not mission-killed.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(target);

        sim.Weapons.ApplyMissileHitOnAircraft(target, 20.0, LethalWarhead(), "TestLauncher");

        Assert.True(target.Alive, "one wound (0.5–0.9) does not kill a pristine jet");
        var loss = 1.0 - target.Integrity;
        Assert.InRange(loss, 0.5 - 1e-9, 0.9 + 1e-9);
        // Exactly one subsystem takes the hit's location roll - the other three are intact.
        var damaged = new[] { target.Subsystems.Engine, target.Subsystems.Radar,
                              target.Subsystems.FlightControls, target.Subsystems.Pilot }
            .Where(h => h < 1.0).ToList();
        Assert.Single(damaged);
        Assert.Equal(target.Integrity, damaged[0], 9); // the same amount on both channels
        Assert.DoesNotContain(sim.Events, e =>
            e.Type == SimEventType.Damage || e.Type == SimEventType.Crash || e.Type == SimEventType.Kill);
    }

    [Fact]
    public void The_Location_Roll_Reaches_All_Four_Subsystems_And_Keeps_The_Accounting()
    {
        // 400 wound hits on 400 fresh jets: every subsystem is struck at least once
        // (the weights are 0.30/0.20/0.25/0.25 - no arm of the table is dead), and
        // every hit's damage is accounted on both channels identically.
        var sim = NewSim();
        var counts = new Dictionary<AircraftSubsystem, int>
        {
            [AircraftSubsystem.Engine] = 0, [AircraftSubsystem.Radar] = 0,
            [AircraftSubsystem.FlightControls] = 0, [AircraftSubsystem.Pilot] = 0,
        };
        for (var i = 0; i < 400; i++)
        {
            var jet = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
            sim.Aircraft.Add(jet);
            sim.Weapons.ApplyMissileHitOnAircraft(jet, 20.0, LethalWarhead(), "TestLauncher");

            var damaged = new[] { (AircraftSubsystem.Engine, jet.Subsystems.Engine),
                                  (AircraftSubsystem.Radar, jet.Subsystems.Radar),
                                  (AircraftSubsystem.FlightControls, jet.Subsystems.FlightControls),
                                  (AircraftSubsystem.Pilot, jet.Subsystems.Pilot) }
                .Where(x => x.Item2 < 1.0).ToList();
            Assert.Single(damaged); // exactly one subsystem per hit
            Assert.Equal(jet.Integrity, damaged[0].Item2, 9); // both channels, same amount
            counts[damaged[0].Item1]++;
        }

        foreach (var (kind, count) in counts)
            Assert.True(count > 0, $"the location roll never struck the {kind} in 400 draws");
        Assert.Equal(400, counts.Values.Sum());
    }

    [Fact]
    public void The_Location_Roll_Is_Deterministic_Per_Seed()
    {
        // The draw order is the contract: two same-seed battles running the same damage
        // sequence (wounds through the fuze path, then full-damage hits through the raw
        // path - the latter crossing subsystems and raising the loss events) end with
        // identical state and identical event sequences.
        static List<(SimEventType Type, string Message)> RunSequence(BattleSimulation sim)
        {
            for (var i = 0; i < 20; i++)
            {
                var jet = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
                sim.Aircraft.Add(jet);
                if (i < 10)
                    sim.Weapons.ApplyMissileHitOnAircraft(jet, 20.0, LethalWarhead(), "TestLauncher");
                else
                    sim.Weapons.Lethality.ApplyDamage(jet, 1.0, "TestLauncher");
            }
            return sim.Events.Select(e => (e.Type, e.Message)).ToList();
        }

        var s1 = NewSim();
        var s2 = NewSim();
        var e1 = RunSequence(s1);
        var e2 = RunSequence(s2);

        Assert.Equal(e1, e2);
        Assert.NotEmpty(e1); // the sequence raises events (the full-damage hits cross subsystems)
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(s1.Aircraft[i].Integrity, s2.Aircraft[i].Integrity, 12);
            Assert.Equal(Health(s1.Aircraft[i]), Health(s2.Aircraft[i]));
        }
    }

    // --- The mission effects of a loss (the weapons path, named in the log) -----------

    /// <summary>
    /// Strike jets until one loses <paramref name="kind"/>: each jet is pre-wounded on
    /// the kind (0.3 left) and takes one 0.4 hit, so the roll fires the kind's loss
    /// effect on ~w(kind) of them (the others take the 0.4 on a healthy subsystem -
    /// no crossing). The draws are deterministic (fixed seed), so the effect fires
    /// within a handful of attempts.
    /// </summary>
    private static Aircraft StrikeUntilLossFires(BattleSimulation sim, AircraftSubsystem kind, int attempts = 40)
    {
        for (var i = 0; i < attempts; i++)
        {
            var jet = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
            sim.Aircraft.Add(jet);
            jet.Subsystems.Damage(kind, 0.7); // 0.3 left: any hit on the kind crosses it
            sim.Weapons.Lethality.ApplyDamage(jet, 0.4, "TestLauncher");
            if (jet.Subsystems.Lost(kind)) return jet;
        }
        Assert.Fail($"the {kind} loss never fired in {attempts} draws");
        return null!;
    }

    [Fact]
    public void Engine_Loss_Logs_The_Loss_And_Knocks_The_Thrust_Out()
    {
        // The engine loss: the jet keeps flying (the structural channel took only the
        // 0.4 - Integrity 0.6), the log names the subsystem, and the engine factor is
        // zero - the jet glides (the pilot's glide-vs-eject decision plays out below).
        var sim = NewSim();
        var jet = StrikeUntilLossFires(sim, AircraftSubsystem.Engine);

        Assert.True(jet.Alive, "an engine loss is not an airframe loss — the jet glides");
        Assert.Equal(0.6, jet.Integrity, 9);
        Assert.Equal(0.0, jet.EffectiveThrust(false, 1.0, 300), 9); // no thrust: the glide
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Damage && e.Message.Contains("lost engine power"));
    }

    [Fact]
    public void Radar_Loss_Logs_The_Loss_And_Darks_The_Radar()
    {
        // The radar loss: the jet keeps flying, but the radar is dark *now* (the
        // illumination coupling reads RadarOn, so a SARH missile in flight loses its
        // illumination the same tick), and the log names the subsystem.
        var sim = NewSim();
        var jet = StrikeUntilLossFires(sim, AircraftSubsystem.Radar);

        Assert.True(jet.Alive);
        Assert.Equal(0.6, jet.Integrity, 9);
        Assert.False(jet.RadarOn, "a lost radar is dark immediately, not next tick");
        Assert.False(jet.RadarServiceable);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Damage && e.Message.Contains("lost its radar"));
    }

    [Fact]
    public void Flight_Controls_Loss_Crashes_The_Jet_And_Logs_The_Cause()
    {
        // The controls loss: unrecoverable (the sim has no spin dynamics) - the jet is
        // destroyed here and the loss is logged as a crash naming the cause (a mission
        // kill: a Crash, not a Kill, because the weapon did not destroy the airframe -
        // the loss did).
        var sim = NewSim();
        var jet = StrikeUntilLossFires(sim, AircraftSubsystem.FlightControls);

        Assert.False(jet.Alive, "lost controls crash the jet");
        Assert.Equal(0.0, jet.Integrity, 9);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Damage && e.Message.Contains("lost its flight controls"));
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Crash && e.Message.Contains("lost control and crashed"));
        Assert.DoesNotContain(sim.Events, e => e.Type == SimEventType.Kill);
    }

    [Fact]
    public void Pilot_Loss_Crashes_The_Jet_And_Logs_The_Cause()
    {
        // The pilot loss: the pilot is killed - the jet crashes, the log names the
        // subsystem and the cause.
        var sim = NewSim();
        var jet = StrikeUntilLossFires(sim, AircraftSubsystem.Pilot);

        Assert.False(jet.Alive, "a killed pilot crashes the jet");
        Assert.Equal(0.0, jet.Integrity, 9);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Damage && e.Message.Contains("pilot was killed"));
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Crash && e.Message.Contains("pilot was killed"));
        Assert.DoesNotContain(sim.Events, e => e.Type == SimEventType.Kill);
    }

    // --- Radar kill -> no shots (the gate and the pilot agree) --------------------------

    [Fact]
    public void Radar_Kill_Refuses_Radar_Guided_Shots_At_The_Gate()
    {
        // The spec's named effect: radar kill - no shots. A dark radar refuses every
        // radar-guided type (SARH rides the launcher's illumination, ARH is cued by the
        // radar fix); the IR seeker is passive and unaffected - a radar-dead jet still
        // fights at close range. The healthy launcher on the same geometry takes both
        // (the pair's control).
        var sim = NewSim();
        var ir = TestData.MissileCatalog().Find("AIM-9X")!;
        var arh = TestData.MissileCatalog().Find("AIM-120D")!;
        var radarDead = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(ir, 4).WithMissile(arh, 4), heading: 0);
        radarDead.Subsystems.Damage(AircraftSubsystem.Radar, 1.0);
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(ir, 4).WithMissile(arh, 4), heading: 0);
        var tail = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: 0);
        var headOn = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(radarDead); sim.Aircraft.Add(healthy);
        sim.Aircraft.Add(tail); sim.Aircraft.Add(headOn);

        Assert.False(sim.Weapons.TryLaunchMissile(radarDead, ContactFlying(headOn, radarDead.Pos, Math.PI), arh),
            "a radar-dead jet's ARH launch must be refused");
        Assert.True(sim.Weapons.TryLaunchMissile(radarDead, ContactFlying(tail, radarDead.Pos, 0.0), ir),
            "the IR seeker is passive — a radar-dead jet still fires it");
        Assert.True(sim.Weapons.TryLaunchMissile(healthy, ContactFlying(headOn, healthy.Pos, Math.PI), arh));
        Assert.True(sim.Weapons.TryLaunchMissile(healthy, ContactFlying(tail, healthy.Pos, 0.0), ir));
    }

    [Fact]
    public void Radar_Kill_Keeps_The_Pilot_From_Panning_The_Shot_The_Gate_Would_Refuse()
    {
        // The decision/gate agreement rule (as in T4.3(c)): the pilot's envelope
        // decision carries the same radar check, so a radar-dead jet does not plan a
        // radar-guided shot the gate would refuse - it stays Engage with no missile
        // and no Fox 1. The healthy pilot on the same geometry fires (the pair's
        // control).
        var (simW, pW, aW, bW) = RadarDeadPair(radarDead: true);
        aW.Contacts.Add(ContactFlying(bW, aW.Pos, 0.0));
        pW.Update(simW, 0.1);
        Assert.Equal(PilotState.Engage, pW.State);
        Assert.Empty(simW.Missiles);
        Assert.DoesNotContain(RadioCalls(simW), m => m.Contains("Fox 1"));

        var (simH, pH, aH, bH) = RadarDeadPair(radarDead: false);
        aH.Contacts.Add(ContactFlying(bH, aH.Pos, 0.0));
        pH.Update(simH, 0.1);
        Assert.Equal(PilotState.Attack, pH.State);
        Assert.Single(simH.Missiles);
    }

    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) RadarDeadPair(bool radarDead)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Sarh, 4), heading: 0); // radar-guided only
        if (radarDead) a.Subsystems.Damage(AircraftSubsystem.Radar, 1.0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: 0);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var pilot = RegisterPilot(sim, a);
        return (sim, pilot, a, b);
    }

    [Fact]
    public void A_Radar_Dead_Jet_Keeps_Its_Radar_Off()
    {
        // The emission discipline reads the subsystem: a healthy non-stealth jet
        // transmits; once the radar subsystem is lost it stays dark whatever the
        // discipline says (the sensors and the jammer gate read this with the
        // deliberate one-tick lag).
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var pilot = RegisterPilot(sim, a);

        pilot.Update(sim, 0.1);
        Assert.True(a.RadarOn, "a healthy non-stealth jet transmits");

        a.Subsystems.Damage(AircraftSubsystem.Radar, 1.0);
        pilot.Update(sim, 0.1);
        Assert.False(a.RadarOn, "a radar-dead jet stays dark");
    }

    // --- The engine-loss response: glide home, or eject -------------------------------

    [Fact]
    public void An_Engine_Loss_Within_Glide_Reach_Heads_For_Base()
    {
        // Base inside the glide reach (Tuning.Subsystems.GlideRatio x AGL): the pilot
        // heads home - the same discrete RTB decision as the fuel/damage aborts (with
        // ReactionTime 0 it applies at once), and the log names the cause (a dead
        // engine burns no fuel, so the fuel call cannot be it).
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(8_000, 8_000, 3_000),
            new Loadout().WithMissile(MissileTypes.Ir, 2)); // armed: keeps the weapons-dry RTB out
        a.Subsystems.Damage(AircraftSubsystem.Engine, 1.0);
        sim.Aircraft.Add(a);
        var pilot = RegisterPilot(sim, a);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Rtb, pilot.State);
        var basePos = sim.Area.BasePosition(Faction.Blue);
        Assert.Equal(basePos.X, pilot.TaskPoint.X, 3);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Info && e.Message.Contains("engine failure") && e.Message.Contains("gliding"));
    }

    [Fact]
    public void An_Engine_Loss_Outside_Glide_Reach_Ejects()
    {
        // Base out of the glide reach: eject, now (an emergency is not held for the
        // reaction time). The jet is lost - not flying, not landed safely - and the
        // Ejected event names the cause: a mission kill, measurable in the log, not a
        // shoot-down.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(30_000, 30_000, 1_500),
            new Loadout().WithMissile(MissileTypes.Ir, 2));
        a.Subsystems.Damage(AircraftSubsystem.Engine, 1.0);
        sim.Aircraft.Add(a);
        var pilot = RegisterPilot(sim, a);

        pilot.Update(sim, 0.1);

        Assert.False(a.Alive, "the ejected jet is lost");
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Ejected && e.Message.Contains("ejected") && e.Message.Contains("engine failure"));

        // The next tick retires the pilot (the jet is gone).
        pilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Dead, pilot.State);
    }

    // --- The degradation ramps (wounded subsystems, not lost ones) ---------------------

    [Fact]
    public void A_Wounded_Engine_Makes_Only_Its_Share_Of_Thrust()
    {
        // The engine channel is pure proportional: a 50%-damaged engine makes half
        // the thrust (the structural channel is untouched - Integrity 1.0 on both).
        var sim = NewSim();
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        var wounded = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        wounded.Subsystems.Damage(AircraftSubsystem.Engine, 0.5);

        var full = healthy.EffectiveThrust(false, 1.0, 300);
        Assert.Equal(full * 0.5, wounded.EffectiveThrust(false, 1.0, 300), 6);

        wounded.Subsystems.Damage(AircraftSubsystem.Engine, 0.5); // now lost
        Assert.Equal(0.0, wounded.EffectiveThrust(false, 1.0, 300), 9);
    }

    [Fact]
    public void A_Wounded_Radar_Sees_Less_And_A_Lost_One_Nothing()
    {
        // The radar-only detection channel: the same 0.5-floor ramp as the sensor
        // suite's structural term - a wounded radar sees less, a lost one is dark.
        var sim = NewSim();
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        var wounded = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));

        Assert.Equal(1.0, healthy.EffectiveRadarFactor, 9);
        wounded.Subsystems.Damage(AircraftSubsystem.Radar, 0.5);
        Assert.Equal(0.75, wounded.EffectiveRadarFactor, 9); // 0.5 + 0.5 x 0.5
        wounded.Subsystems.Damage(AircraftSubsystem.Radar, 0.5);
        Assert.Equal(0.0, wounded.EffectiveRadarFactor, 9); // lost: dark
    }

    [Fact]
    public void Damaged_Controls_Cost_G_Authority()
    {
        // The controls channel rides EffectiveMaxG on the same 0.5-floor ramp: a
        // 50%-damaged control run costs a quarter of the G authority (the structural
        // term untouched - Integrity 1.0 on both). Lost controls crash the jet, so
        // the floor is all a wounded-control jet ever sees.
        var sim = NewSim();
        var healthy = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        var wounded = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        wounded.Subsystems.Damage(AircraftSubsystem.FlightControls, 0.5);

        Assert.Equal(healthy.Model.MaxG, healthy.EffectiveMaxG, 9); // 1.0 x 1.0: unchanged
        Assert.Equal(healthy.EffectiveMaxG * 0.75, wounded.EffectiveMaxG, 6); // x (0.5 + 0.5 x 0.5)

        // The live hard-G ceiling and instantaneous turn rate follow the same damage
        // factor (squared, for the transient margin), so the pilot's F-pole decision and
        // the flight model agree that the wounded controls cannot pull the pristine bank.
        var controlsFactor = 0.5 + 0.5 * 0.5; // 0.75
        Assert.Equal(healthy.HardMaxG, Math.Min(healthy.Model.MaxG * 1.8, 13.0), 9);
        Assert.Equal(healthy.HardMaxG * controlsFactor * controlsFactor, wounded.HardMaxG, 6);
        Assert.True(wounded.InstantaneousTurnRate < healthy.InstantaneousTurnRate,
            "damaged flight controls must lower the instantaneous turn rate");
    }

    // --- The pilot-injury penalties (G and SA) -----------------------------------------

    [Fact]
    public void An_Injured_Pilot_Blacks_Out_Earlier()
    {
        // The spec's G penalty: an injured pilot's G tolerance degrades on the
        // 0.7 + 0.3 x health ramp - a 50%-injured top-skill pilot blacks out at
        // 7.65 g instead of 9 g. Held at 8 g (between the two thresholds), the
        // injured pilot goes out in the standard 5.5 s exposure; the healthy one
        // never accumulates.
        var (simH, aH, pH) = GlocBattle(skill: 1.0, pilotHealth: 1.0);
        var (simI, aI, pI) = GlocBattle(skill: 1.0, pilotHealth: 0.5);
        Assert.Equal(9.0, pH.GLocThreshold, 3);
        Assert.Equal(7.65, pI.GLocThreshold, 3);

        HoldLoad(simH, aH, pH, 55, 8.0);
        HoldLoad(simI, aI, pI, 55, 8.0);

        Assert.False(pH.IsUnconscious, "8 g is below the healthy top-skill pilot's 9 g threshold");
        Assert.True(pI.IsUnconscious, "8 g is above the injured pilot's 7.65 g threshold");
        Assert.Contains(simI.Events, e => e.Type == SimEventType.Info && e.Message.Contains("blacks out"));
    }

    [Fact]
    public void An_Injured_Pilot_Loses_The_Picture_Faster_Under_Workload()
    {
        // The spec's SA penalty, decay half: an injured pilot's SA decay time
        // stretches by 0.5 + 0.5 x health (x 0.75 at half health) - the same 10 s
        // of evade workload costs the injured pilot more picture.
        var (simH, aH, pH) = SaBattle(skill: 1.0, pilotHealth: 1.0);
        var (simI, aI, pI) = SaBattle(skill: 1.0, pilotHealth: 0.5);
        pH.SituationalAwareness = 0.5;
        pI.SituationalAwareness = 0.5;
        var mH = InboundMissile(simH, aH); simH.Missiles.Add(mH);
        var mI = InboundMissile(simI, aI); simI.Missiles.Add(mI);

        for (var i = 0; i < 100; i++) { pH.Update(simH, 0.1); pI.Update(simI, 0.1); }

        Assert.True(pI.SituationalAwareness < pH.SituationalAwareness - 0.05,
            "the injured pilot must lose the picture faster under the same workload");
    }

    [Fact]
    public void An_Injured_Pilot_Regains_The_Picture_Slower()
    {
        // The SA penalty, recovery half: the recovery time stretches by 1.5 - 0.5 x
        // health (x 1.25 at half health) - from the same degraded level, the healthy
        // pilot is whole in 12 s, the injured one needs 15 s.
        var (simH, aH, pH) = SaBattle(skill: 1.0, pilotHealth: 1.0);
        var (simI, aI, pI) = SaBattle(skill: 1.0, pilotHealth: 0.5);
        pH.SituationalAwareness = 0.2;
        pI.SituationalAwareness = 0.2;

        for (var i = 0; i < 120; i++) { pH.Update(simH, 0.1); pI.Update(simI, 0.1); } // 12 s
        Assert.Equal(1.0, pH.SituationalAwareness, 3); // 0.8 x 15 s at full health
        Assert.True(pI.SituationalAwareness < 1.0, "the injured pilot needs 0.8 × 18.75 s = 15 s");

        for (var i = 0; i < 35; i++) { pH.Update(simH, 0.1); pI.Update(simI, 0.1); } // +3.5 s
        Assert.Equal(1.0, pI.SituationalAwareness, 3);
    }

    /// <summary>A single-aircraft battle with a pilot on an Engage order (G-LOC harness).</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) GlocBattle(double skill, double pilotHealth)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: skill);
        if (pilotHealth < 1.0) a.Subsystems.Damage(AircraftSubsystem.Pilot, 1.0 - pilotHealth);
        sim.Aircraft.Add(a);
        var pilot = RegisterPilot(sim, a);
        return (sim, a, pilot);
    }

    /// <summary>
    /// Run <paramref name="ticks"/> pilot steps, forcing the aircraft to a coordinated-turn
    /// bank producing <paramref name="loadG"/> g before each step (the harness holds the
    /// load; mirrors the G-LOC harness in <see cref="PilotPhysiologyTests"/>).
    /// </summary>
    private static void HoldLoad(BattleSimulation sim, Aircraft a, Pilot pilot, int ticks, double loadG)
    {
        for (var i = 0; i < ticks; i++)
        {
            a.Bank = loadG > 1.0 ? Math.Acos(1.0 / loadG) : 0.0;
            pilot.Update(sim, 0.1);
        }
    }

    /// <summary>A single-aircraft battle with a pilot on an Engage order (SA harness).</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) SaBattle(double skill, double pilotHealth)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: skill);
        if (pilotHealth < 1.0) a.Subsystems.Damage(AircraftSubsystem.Pilot, 1.0 - pilotHealth);
        sim.Aircraft.Add(a);
        var pilot = RegisterPilot(sim, a);
        return (sim, a, pilot);
    }

    /// <summary>
    /// A live enemy missile inbound from 1 km ahead (mirrors the SA harness) - seeker
    /// active (N5: the MAW cues a seeker-active missile only).
    /// </summary>
    private static Missile InboundMissile(BattleSimulation sim, Aircraft a) => new(sim.NextId())
    {
        Type = MissileTypes.Ir,
        LauncherId = 999,
        Faction = Faction.Red,
        TargetId = a.Id,
        Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east
        Vel = new Vec3(-100, 0, 0),
        State = MissileState.Seek,
    };
}
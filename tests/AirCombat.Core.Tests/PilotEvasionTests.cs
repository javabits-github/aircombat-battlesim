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
/// Tests for the pilot's evasion layer (<see cref="PilotEvasion"/>): the inbound-missile
/// response - the maneuver selection table for the situation (behind / very close /
/// radar-guided notch / energy bands), the pitbull hard break, and the F-pole energy
/// escape - plus the head-on defense (the Thach weave and the coordinated defensive
/// split) and the N5 break scatter (the imperfect defender: the seeded, skill-scaled
/// commit latency + rotated reference). The reaction gate that delays the evade decision
/// is the physiology layer's; its gate-behaviour tests live in
/// <see cref="PilotPhysiologyTests"/>. Every behavioral test drives the pilot through its
/// public surface (no collaborator internals); the one exception is the scatter's
/// reference-rotation geometry, pinned directly as the pure arithmetic it is (the same
/// convention PilotControlShaperTests pin the steering laws with).
/// </summary>

public class PilotEvasionTests
{
    // --- Missile inbound ---------------------------------------------------------

    [Fact]
    public void An_Inbound_Missile_Triggers_Evade()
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
        // active (N5: the MAW only cues a missile whose seeker is on).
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

        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.True(a.Afterburner, "Expected the pilot to light afterburners while evading");
    }

    // --- Combat-maneuver execution ---------------------------------------------------

    [Fact]
    public void Evading_A_Missile_Behind_Runs_A_Lag_Displacement_Roll()
    {
        var sim = NewSim();
        // Skill 1.0: this test pins the *selection* (a lag-displacement roll), and the N5
        // break scatter (commit latency + rotated reference) would delay/deflect it at
        // lower skill - a top-skill pilot draws no scatter and breaks perfectly.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound from behind (due south) -> aspect ~ π, seeker
        // active (N5's MAW gate).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 19_000, 8_000), // 1 km behind
            Vel = new Vec3(0, 100, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, pilot.State);
        // The missile is behind -> a lag-displacement roll: a hard roll, no turn, afterburners.
        Assert.True(Math.Abs(pilot.RollCommand) > 1.0,
            $"Expected a lag-displacement roll, got RollCommand {pilot.RollCommand:F2}");
        Assert.Equal(0.0, pilot.TurnCommand, 9);
        Assert.True(a.Afterburner, "Expected afterburners while rolling");
    }

    // --- Combat-maneuver selection (every catalog-reachable maneuver; the F3 climb-gated
    // sheds' positive path is the thrust-rich test below) ----------------------------

    /// <summary>
    /// Set up a pilot evading a missile at the given bearing (from the aircraft) and
    /// range, with the given speed and altitude, and return the pilot after one update
    /// tick. Only the pilot is updated (not the flight model), so the geometry is stable.
    /// The missile's seeker type defaults to the built-in IR; <paramref name="type"/>
    /// swaps it (T4.3(d): the radar-guided types take the notch). <paramref name="model"/>
    /// swaps the airframe (F3 seam: the climb-authority gate's positive path needs a
    /// thrust-rich fixture - no shipped catalog airframe holds a climb at merge speed).
    /// Skill is 1.0: these tests pin the *selection* table, and the N5 break scatter
    /// (commit latency + rotated reference) delays/deflects it at lower skill - a
    /// top-skill pilot draws no scatter and the selection is the pre-N5 one.
    /// </summary>
    private Pilot EvadeSetup(double speed, double alt, double bearing, double range,
        MissileType? type = null, AircraftModel? model = null)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, alt), model: model, skill: 1.0);
        a.Speed = speed;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        var m = new Missile(sim.NextId())
        {
            Type = type ?? MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = a.Pos + Vec3.FromHeading(bearing) * range,
            Vel = Vec3.FromHeading(bearing + Math.PI) * 300, // closing in
            State = MissileState.Seek, // N5: the MAW cues a seeker-active missile only
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);
        return pilot;
    }

    // F3 re-pin: the climb-shed picks (HighYoYoDefense, Pitchback) are gated on climb
    // authority at the up-leg power setting - the Conv fixture holds no real climb at the
    // merge-speed band (the measured floor: every catalog jet's authority is negative at
    // 0.7+ MaxSpeed on half throttle), so those geometries fall through to the scissors
    // family (wings-level turns, the same part-power bleed, no climb). The gate's positive
    // path (a thrust-rich jet that *can* climb still picks the shed) is the dedicated test
    // below; the fast/low and mid/on-side rows were never climb-gated and are unchanged.
    [Theory]
    [InlineData(ManeuverKind.LagDisplacementRoll, 300, 5_000, Math.PI, 3_000)]    // behind
    [InlineData(ManeuverKind.Break, 300, 5_000, 0, 1_000)]                        // very close, high
    [InlineData(ManeuverKind.GunsDefense, 300, 1_000, 0, 1_000)]                   // very close, low
    [InlineData(ManeuverKind.FlatScissors, 500, 10_000, 0, 3_000)]                // fast, high: no climb authority -> flat scissors
    [InlineData(ManeuverKind.FlatScissors, 500, 1_000, Math.PI / 2, 3_000)]        // fast, low
    [InlineData(ManeuverKind.RollingScissors, 500, 5_000, Math.PI / 2, 3_000)]     // fast, mid, on side
    [InlineData(ManeuverKind.RollingScissors, 500, 5_000, 0, 3_000)]               // fast, mid, ahead: no climb authority -> rolling scissors
    [InlineData(ManeuverKind.LowYoYo, 150, 5_000, 0, 3_000)]                       // slow, close
    [InlineData(ManeuverKind.UnloadedExtension, 150, 5_000, 0, 6_000)]             // slow, far
    [InlineData(ManeuverKind.Scissors, 300, 5_000, Math.PI / 2, 3_000)]            // moderate, mid, on side
    [InlineData(ManeuverKind.DefensiveSplit, 300, 5_000, 0, 3_000)]                // moderate, mid, ahead
    [InlineData(ManeuverKind.DefensiveSpiral, 300, 5_000, 0, 6_000)]               // moderate, far
    public void Evade_Selection_Matches_The_Tactical_Situation(
        ManeuverKind expected, double speed, double alt, double bearing, double range)
    {
        var pilot = EvadeSetup(speed, alt, bearing, range);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    /// <summary>
    /// F3's positive path: the climb-authority gate is a decision rule, not a catalog
    /// artifact. No shipped airframe holds a real climb at the merge-speed band on the
    /// yo-yo up-leg's half throttle (the measured floor - every jet's authority is
    /// negative at 0.7+ MaxSpeed), so the shipped evasion falls through to the scissors
    /// family; but a thrust-rich fixture whose authority clears the floor still selects
    /// the climb-shed maneuvers (HighYoYoDefense high, Pitchback mid) - the gate refuses
    /// only what the airframe cannot physically fly.
    /// </summary>
    [Theory]
    [InlineData(ManeuverKind.HighYoYoDefense, 10_000)]   // fast, high: authority -> climb to shed
    [InlineData(ManeuverKind.Pitchback, 5_000)]          // fast, mid, ahead: authority -> climb to shed
    public void A_ThrustRich_Jet_With_Climb_Authority_Still_Picks_The_Climb_Sheds(
        ManeuverKind expected, double alt)
    {
        var model = ConvModel(militaryThrust: 400_000, maxThrust: 600_000);
        var pilot = EvadeSetup(500, alt, 0, 3_000, model: model);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    /// <summary>
    /// The same selection table for a <b>radar-guided</b> missile (T4.3(d)): the notch is
    /// the radar-seeker countermeasure - fly the missile's line of sight perpendicular and
    /// hold it (the PN command dies with the closing speed). It wins over the energy bands
    /// (a radar missile in the terminal band is notched whatever the speed/altitude), but
    /// the committed-missile branches still come first: one behind has already been notched
    /// or passed (the lag-displacement roll), one within 2 km is committed (the break).
    /// </summary>
    [Theory]
    [InlineData(ManeuverKind.Notch, 300, 5_000, 0, 3_000)]                   // moderate, mid, ahead
    [InlineData(ManeuverKind.Notch, 300, 5_000, Math.PI / 2, 3_000)]         // moderate, mid, on side
    [InlineData(ManeuverKind.Notch, 500, 10_000, 0, 3_000)]                  // fast, high: notch beats the shed
    [InlineData(ManeuverKind.Notch, 150, 5_000, 0, 3_000)]                   // slow, close: notch beats the gain
    [InlineData(ManeuverKind.LagDisplacementRoll, 300, 5_000, Math.PI, 3_000)] // behind: roll beats the notch
    [InlineData(ManeuverKind.Break, 300, 5_000, 0, 1_000)]                   // very close, high: break beats the notch
    [InlineData(ManeuverKind.GunsDefense, 300, 1_000, 0, 1_000)]             // very close, low: break beats the notch
    public void Evade_Selection_Radar_Guided_Missiles_Get_The_Notch(
        ManeuverKind expected, double speed, double alt, double bearing, double range)
    {
        var pilot = EvadeSetup(speed, alt, bearing, range, MissileTypes.Arh);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    [Fact]
    public void The_Same_Geometry_Notches_A_Radar_Missile_But_Not_An_IR_One()
    {
        // The seeker type is the whole difference (T4.3(d)): a heat seeker is not a Doppler
        // seeker - flying its line of sight perpendicular does not blind it, so the IR
        // missile keeps the energy/geometry picks (the table above), while the radar one is
        // notched. The honest basis is the RWR threat library's seeker-type read - the same
        // one the pitbull state and the radio call use (no god view).
        var radar = EvadeSetup(300, 5_000, 0, 3_000, MissileTypes.Arh);
        var ir = EvadeSetup(300, 5_000, 0, 3_000);
        Assert.Equal(PilotState.Evade, radar.State);
        Assert.Equal(ManeuverKind.Notch, radar.ActiveManeuver);
        Assert.Equal(PilotState.Evade, ir.State);
        Assert.Equal(ManeuverKind.DefensiveSplit, ir.ActiveManeuver);
    }

    [Fact]
    public void A_HeadOn_Aircraft_With_A_Mate_Triggers_A_ThachWeave()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300), heading: 0);
        leader.Speed = 300;
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300), heading: 0);
        wingman.Speed = 300;
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        // The leader's current target (off to the side, in the guns envelope).
        var c = NewAircraft(sim, Faction.Red, new Vec3(20_300, 20_500, 8_000));
        sim.Aircraft.Add(c);
        // A head-on enemy (directly ahead, closing fast) that is NOT the leader's target.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: Math.PI);
        b.Speed = 300;
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        // The leader sees both; c has the higher quality so it is the target, and b is the
        // head-on threat. The weave supersedes the guns attack on c.
        leader.Contacts.Add(new Contact { TargetId = c.Id, EstimatedPosition = c.Pos, EstimatedVelocity = Vec3.Zero, Range = (c.Pos - leader.Pos).Length, Quality = 1.0, Source = SensorType.Radar });
        leader.Contacts.Add(new Contact { TargetId = b.Id, EstimatedPosition = b.Pos, EstimatedVelocity = b.Velocity, Range = (b.Pos - leader.Pos).Length, Quality = 0.5, Source = SensorType.Radar });
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1);

        Assert.Equal(ManeuverKind.ThachWeave, lpilot.ActiveManeuver);
    }

    [Fact]
    public void A_Mate_Also_Evading_Triggers_A_Coordinated_DefensiveSplit()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the split *selection* - the N5 scatter would delay it
        // at lower skill (a top-skill pilot draws no scatter).
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 5_000), skill: 1.0);
        leader.Speed = 300;
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 5_000), skill: 1.0);
        wingman.Speed = 300;
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // Both have an inbound missile ahead at moderate range -> both evade. The wingman
        // (updated second) sees the leader in Evade and runs a coordinated defensive split.
        foreach (var a in new[] { leader, wingman })
        {
            var m = new Missile(sim.NextId())
            {
                Type = MissileTypes.Ir,
                LauncherId = 999,
                Faction = Faction.Red,
                TargetId = a.Id,
                Pos = a.Pos + Vec3.FromHeading(0) * 3_000,
                Vel = Vec3.FromHeading(Math.PI) * 300, // closing in
                State = MissileState.Seek, // N5: the MAW cues a seeker-active missile only
            };
            sim.Missiles.Add(m);
        }

        lpilot.Update(sim, 0.1);
        wpilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, wpilot.State);
        Assert.Equal(ManeuverKind.DefensiveSplit, wpilot.ActiveManeuver);
    }

    // --- Hard break and energy escape (the F-pole) ------------------------------------

    [Fact]
    public void A_Pitbull_Missile_Is_Evaded_With_A_Hard_Break()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the pitbull *selection* (a committed Break) - the N5
        // scatter would delay it at lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // ReactionTime = 0 (the default): the evade reflex applies immediately.
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, in pitbull mode (datalink lost - committed to a
        // fixed intercept point, cannot re-aim), within the 7 km missile-approach band;
        // seeker active (N5's MAW gate).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
            PitbullActive = true,
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1); // MAW -> evade (immediate) -> DoEvade

        Assert.Equal(PilotState.Evade, pilot.State);
        // A pitbull missile is committed to a fixed point and cannot re-aim, so the pilot
        // turns away with a hard break (the missile cannot follow) rather than the usual
        // situation-dependent defensive maneuver.
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Pilot_That_Cannot_Outturn_The_Missile_Escapes_With_Energy_The_Fpole()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the F-pole *selection* - the N5 scatter would delay it
        // at lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0, skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // ReactionTime = 0 (the default): the missile-approach reflex applies immediately.
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        sim.Missiles.Add(AgileIrInbound(sim, a));

        // Drive the MAW's estimated missile velocity directly (a testability seam that
        // sidesteps the noisy MAW track, which would otherwise need many ticks to converge).
        // At 850 m/s in the thin air at 8000 m this missile's available aero g is ~63 g,
        // above its 45 g design cap: it turns at ~0.52 rad/s, faster than the pilot
        // (300 m/s, 8 g airframe: ~0.42 rad/s). The F-pole says a turning maneuver is
        // futile; the pilot must escape with energy instead.
        ew.InboundMissileVelocity = new Vec3(0, -850, 0);

        pilot.Update(sim, 0.1); // MAW -> evade (immediate) -> DoEvade -> F-pole

        Assert.Equal(PilotState.Evade, pilot.State);
        // F2 re-pin: the F-pole's energy escape is a *gain* only for a jet that is actually
        // slow. This jet flies at 300 m/s - already above the speed the dive exists to gain
        // (the LowYoYo exit rule's own threshold, StallSpeed * 1.5 = 195 m/s) - so a
        // LowYoYo/UnloadedExtension ends on its first check: the 1.1 s flap cycle. The
        // F-pole selector reads the same boundary: a fast jet that cannot out-turn the
        // missile flies a hard break instead - its exit is the geometric one (the reference
        // swings 90 deg around the nose, or the range opens), never stubbed.
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver);
    }

    /// <summary>
    /// F2's other side: a genuinely slow jet (below the stub's exit threshold) keeps the
    /// classic energy escape - the dive is a real gain for it, the yo-yo never stubs.
    /// Same agile missile, same geometry; the jet flies at 150 m/s, below the F-pole
    /// boundary (StallSpeed * 1.5 = 195 m/s).
    /// </summary>
    [Fact]
    public void A_Slow_Pilot_That_Cannot_Outturn_The_Missile_Still_Dives_For_Energy_The_Fpole()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the F-pole *selection* - the N5 scatter would delay it
        // at lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0, skill: 1.0);
        a.Speed = 150; // below the F-pole boundary: StallSpeed * 1.5 = 195 m/s
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        sim.Missiles.Add(AgileIrInbound(sim, a));
        ew.InboundMissileVelocity = new Vec3(0, -850, 0);

        pilot.Update(sim, 0.1); // MAW -> evade (immediate) -> DoEvade -> F-pole

        Assert.Equal(PilotState.Evade, pilot.State);
        // The F-pole still fires (the slow jet's lift-limited turn rate at 150 m/s is below
        // the missile's), and the escape keeps the energy dive: at 8000 m it has the
        // altitude for a low yo-yo (a dive, then a pull-up); below 3000 m it would be an
        // unloaded extension.
        Assert.Equal(ManeuverKind.LowYoYo, pilot.ActiveManeuver);
    }

    /// <summary>
    /// The F-pole tests' missile: a live enemy IR inbound from 6 km ahead (inside the 7 km
    /// MAW band) - a very agile type (high ClMax*S/m) whose available aero g exceeds the
    /// pilot's turn authority even in the thin air at 8000 m. Seeker active (N5's MAW gate).
    /// </summary>
    private static Missile AgileIrInbound(BattleSimulation sim, Aircraft target) => new(sim.NextId())
    {
        Type = new MissileType
        {
            Name = "Agile IR", FoxNumber = 1, IsRadarGuided = false,
            Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.75, Proximity = 18,
            SeekerRange = 4_000, SeekerError = 15,
            LaunchMass = 80, PropellantMass = 50, BoostThrust = 50_000, BoostTime = 2.0,
            SustainThrust = 12_000, SustainTime = 4.0,
            ReferenceArea = 0.05, Cd0 = 0.15, ClMax = 6.0,
        },
        LauncherId = 999,
        Faction = Faction.Red,
        TargetId = target.Id,
        Pos = new Vec3(20_000, 26_000, 8_000), // 6 km ahead (north)
        Vel = new Vec3(0, -850, 0),            // closing at 850 m/s
        State = MissileState.Seek,
    };

    [Fact]
    public void A_Pilot_That_Can_Outturn_The_Missile_Uses_The_Usual_Defensive_Maneuver()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the *selection* - the N5 scatter would delay it at
        // lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0, skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A fast enemy IR missile inbound from 6 km ahead, seeker active (N5's MAW gate).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 26_000, 8_000), // 6 km ahead (north)
            Vel = new Vec3(0, -850, 0),            // closing at its design speed
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // A fast missile (850 m/s) in the thin air at 8000 m is aero-limited: it can only
        // pull ~11 g, a turn rate (~0.13 rad/s) the pilot (300 m/s, 8 g airframe: ~0.42
        // rad/s) easily out-turns. The F-pole does NOT fire (the pilot is not below the
        // missile's turn capability): a turning maneuver is effective, so the pilot uses
        // the usual situation-dependent defensive maneuver (a defensive spiral at this
        // range), not the energy escape.
        ew.InboundMissileVelocity = new Vec3(0, -850, 0);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(ManeuverKind.DefensiveSpiral, pilot.ActiveManeuver);
    }

    // --- The N5 break scatter (the imperfect defender) --------------------------------

    [Fact]
    public void The_Break_Scatter_Draw_Scales_With_Skill_And_Stays_Within_The_Bounds()
    {
        // The draw is uniform in the skill-scaled band: commit latency [0, max x (1 -
        // skill)], reference error [-max, +max] x (1 - skill). Skill 0 spans the full
        // band; skill 0.5 half of it. A top-skill pilot draws nothing - and consumes no
        // RNG (the T3.1c reaction-variance precedent): a fresh same-seed sim draws the
        // same skill-0.5 scatter whether or not a skill-1.0 "draw" ran first.
        var sim = NewSim();
        for (var i = 0; i < 50; i++)
        {
            var poor = BreakScatter.Draw(sim, 0.0);
            Assert.InRange(poor.CommitLatency, 0.0, Tuning.Evasion.BreakCommitLatencyMax);
            Assert.InRange(poor.ReferenceError,
                -Tuning.Evasion.BreakReferenceErrorMax, Tuning.Evasion.BreakReferenceErrorMax);

            var mid = BreakScatter.Draw(sim, 0.5);
            Assert.InRange(mid.CommitLatency, 0.0, Tuning.Evasion.BreakCommitLatencyMax / 2 + 1e-9);
            Assert.InRange(mid.ReferenceError,
                -Tuning.Evasion.BreakReferenceErrorMax / 2 - 1e-9,
                Tuning.Evasion.BreakReferenceErrorMax / 2 + 1e-9);
        }

        var topA = new BattleSimulation(1234) { Area = BattleArea.ForEra(Era.Modern) };
        var topB = new BattleSimulation(1234) { Area = BattleArea.ForEra(Era.Modern) };
        Assert.Equal(BreakScatter.Perfect, BreakScatter.Draw(topA, 1.0));
        Assert.Equal(BreakScatter.Draw(topB, 0.5), BreakScatter.Draw(topA, 0.5));
    }

    [Fact]
    public void The_Break_Scatter_Is_Deterministic_Per_Seed()
    {
        // The determinism contract: same seed -> same draws -> same battle. Different
        // seeds scatter the engagements differently.
        var s1 = new BattleSimulation(4242) { Area = BattleArea.ForEra(Era.Modern) };
        var s2 = new BattleSimulation(4242) { Area = BattleArea.ForEra(Era.Modern) };
        var s3 = new BattleSimulation(4343) { Area = BattleArea.ForEra(Era.Modern) };
        Assert.Equal(BreakScatter.Draw(s1, 0.3), BreakScatter.Draw(s2, 0.3));
        Assert.NotEqual(BreakScatter.Draw(s1, 0.3), BreakScatter.Draw(s3, 0.3));
    }

    [Fact]
    public void A_Low_Skill_Pilot_Commits_Late_Flying_The_Hard_Break_Fallback_First()
    {
        // N5 lever 2's commit term: at skill 0 the scatter's commit latency (0-1.5 s)
        // delays the committed maneuver - meanwhile the general hard-break defense flies
        // (the fallback: a turn away from the threat at full power, no committed
        // maneuver). Once the latency runs out, the selection takes over. The geometry
        // is stable (only the pilot updates), so the selected maneuver stays active.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 0.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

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
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver); // committing - not yet
        Assert.True(a.Afterburner, "the fallback hard-break defense flies at full power");

        // 2 s of more evasion (past the 1.5 s latency ceiling): the committed maneuver
        // has taken over and, on the stable geometry, stays committed.
        for (var i = 0; i < 20; i++)
            pilot.Update(sim, 0.1);
        Assert.NotEqual(ManeuverKind.None, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Top_Skill_Pilot_Commits_The_Break_Immediately_With_No_Scatter()
    {
        // The scatter's other side: a top-skill pilot draws nothing, so the committed
        // maneuver starts on the very first tick - the pre-N5 perfect break.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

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
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.NotEqual(ManeuverKind.None, pilot.ActiveManeuver); // committed immediately
    }

    [Fact]
    public void The_Execution_Reference_Rotation_Preserves_Range_And_Shifts_The_Bearing()
    {
        // The scatter's execution term (pinned directly - the pure arithmetic): the
        // threat reference is rotated about the aircraft by the error, the horizontal
        // range preserved, the bearing shifted by the error (the flown aspect rides off
        // the true line of sight by that much). Zero error is the identity; a threat
        // straight up/down has no bearing to rotate.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var threat = new Vec3(23_000, 20_000, 8_000); // 3 km due east

        var rotated = PilotEvasion.RotateForExecution(a, threat, Tuning.Evasion.BreakReferenceErrorMax);
        var toRotated = rotated - a.Pos;
        Assert.Equal(3_000, toRotated.Length, 6); // the range is preserved
        Assert.Equal(Math.PI / 2 + Tuning.Evasion.BreakReferenceErrorMax,
            Vec3.HeadingOf(toRotated), 9);

        var identity = PilotEvasion.RotateForExecution(a, threat, 0.0);
        Assert.True((identity - threat).Length < 1e-9, "zero error is the identity");

        var vertical = new Vec3(20_000, 20_000, 11_000); // straight up: no bearing
        var unchanged = PilotEvasion.RotateForExecution(a, vertical, 0.5);
        Assert.True((unchanged - vertical).Length < 1e-9, "a vertical threat has no bearing to rotate");
    }

}
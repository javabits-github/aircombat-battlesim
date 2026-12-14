using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Validation;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// I2 (armed, damageable ships): the naval-strike mechanisms in isolation - the ship's
/// own radar picture and area-defence launch (the SAM site's pattern on a hull), the
/// unarmed/sunken dark-ship invariants (the golden's M9-era contract), the aircraft's
/// surface-return detection (<see cref="Aircraft.SeaContacts"/>), and the pilot's
/// anti-ship side action (the AShM launch at a detected ship). The fuze consequence on
/// a hull (lethal-radius sink / wound semantics) is pinned in
/// <see cref="WeaponsLethalityTests"/>; the battle-level end-to-end chain lives in the
/// naval canary below.
/// </summary>
public class NavalStrikeTests
{
    // --- the ship's own picture (the area defence's sensor) ----------------------

    private static Ship NewArmedShip(BattleSimulation sim, Vec3 pos, int magazine = 8)
    {
        var ship = new Ship(sim.NextId(), magazine)
        {
            Name = "Red Frigate",
            Faction = Faction.Red,
            Pos = pos,
            Sam = MissileTypes.Sam,
            MaxMissiles = magazine,
            RadarState = RadarState.Search,
            RadarRange = 70_000,
        };
        sim.Ships.Add(ship);
        return ship;
    }

    private static Ship NewUnarmedShip(BattleSimulation sim, Vec3 pos)
    {
        var ship = new Ship(sim.NextId(), 0)
        {
            Name = "Red Trader",
            Faction = Faction.Red,
            Pos = pos,
            // The M9-era shape: no SAM, radar dark - no picture, no draws, no behaviour.
        };
        sim.Ships.Add(ship);
        return ship;
    }

    [Fact]
    public void An_Armed_Ship_Detects_An_Aircraft_With_Its_Own_Radar()
    {
        var sim = NewSim();
        var ship = NewArmedShip(sim, new Vec3(20_000, 20_000, 0));
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 30_000, 8_000)); // 10 km north
        sim.Aircraft.Add(target);

        sim.GroundSensors.Update(); // the ship-emitter loop (the ground radar's physics)

        Assert.Contains(ship.Contacts, c => c.TargetId == target.Id);
        Assert.Equal(RadarState.Track, ship.RadarState); // holding a contact -> tracking
    }

    [Fact]
    public void An_Armed_Ship_Fires_Its_SAM_At_An_Aircraft_In_Envelope()
    {
        var sim = NewSim();
        var ship = NewArmedShip(sim, new Vec3(20_000, 20_000, 0));
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 30_000, 8_000)); // 10 km, inside the 25 km envelope
        sim.Aircraft.Add(target);

        sim.GroundSensors.Update(); // the picture first - the area defence reads its own contacts
        ship.Update(sim, 0.1);     // the area-defence step (reload -> target -> launch)

        var m = Assert.Single(sim.Missiles);
        Assert.Equal("SAM", m.Type.Name);
        Assert.Equal(target.Id, m.TargetId);
        Assert.True(m.LauncherIsGround); // a surface launcher: no inherited velocity
        Assert.Equal(7, ship.Missiles);  // the magazine spent one round
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Launch
            && e.Message.Contains("Red Frigate launches SAM"));
    }

    [Fact]
    public void An_Unarmed_Ship_Stays_Dark_And_Silent()
    {
        // The M9-era invariant: an unarmed ship (no SAM, radar off) has no picture,
        // draws no RNG, and launches nothing - the ModernBattle golden's contract.
        var sim = NewSim();
        var ship = NewUnarmedShip(sim, new Vec3(20_000, 20_000, 0));
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 30_000, 8_000)); // right on top of it
        sim.Aircraft.Add(target);

        sim.GroundSensors.Update();
        Assert.Empty(ship.Contacts); // no radar -> no picture
        ship.Update(sim, 0.1);
        Assert.Empty(sim.Missiles); // no SAM -> no launch

        // An armed ship with a dead radar sees nothing either (the gate is both).
        var dark = NewArmedShip(sim, new Vec3(25_000, 20_000, 0));
        dark.RadarState = RadarState.Off;
        sim.GroundSensors.Update();
        Assert.Empty(dark.Contacts);
        dark.Update(sim, 0.1);
        Assert.Empty(sim.Missiles); // still nothing: dark radar -> no picture -> no shot
    }

    [Fact]
    public void A_Sunken_Ship_Goes_Dark_And_Stops_Firing()
    {
        var sim = NewSim();
        var ship = NewArmedShip(sim, new Vec3(20_000, 20_000, 0));
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 30_000, 8_000));
        sim.Aircraft.Add(target);

        // Sink it (the warhead path - inside the lethal radius).
        Assert.True(sim.Weapons.ApplyMissileHitOnShip(ship, 5.0, MissileTypes.Sam, "TestLauncher"));
        Assert.False(ship.Alive);

        sim.GroundSensors.Update(); // the sensor loop forces the wreck dark
        Assert.Equal(RadarState.Off, ship.RadarState);
        Assert.Empty(ship.Contacts);

        ship.Update(sim, 0.1); // the Update guard: a wreck runs no area defence
        Assert.Empty(sim.Missiles);
    }

    // --- the aircraft's surface picture (SeaContacts) -----------------------------

    [Fact]
    public void A_Radar_Detects_A_Ship_As_A_Sea_Contact()
    {
        var sim = NewSim();
        var plane = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(plane);
        // 100 km north - inside the surface-return range (45 km radar x the clutter-scaled
        // RCS 1/4 power), and the contact carries the ship's exact velocity.
        var ship = new Ship(sim.NextId(), 0)
        {
            Name = "Red Trader", Faction = Faction.Red,
            Pos = new Vec3(20_000, 120_000, 0), Speed = 15, // unarmed - the hull return needs no radar
        };
        sim.Ships.Add(ship);

        sim.Sensors.UpdateContacts();

        var c = Assert.Single(plane.SeaContacts);
        Assert.Equal(ship.Id, c.TargetId);
        Assert.Equal(ship.Velocity, c.EstimatedVelocity); // exact: the ship's own velocity
        Assert.InRange(c.Quality, 0.6, 1.0);              // the surface-return quality ramp
        Assert.Equal(SensorType.Radar, c.Source);
    }

    [Fact]
    public void A_Ship_Beyond_The_Surface_Return_Range_Is_Not_Detected()
    {
        var sim = NewSim();
        var plane = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(plane);
        var ship = new Ship(sim.NextId(), 0)
        {
            Name = "Red Trader", Faction = Faction.Red,
            Pos = new Vec3(20_000, 320_000, 0), Speed = 15, // 300 km - beyond the ~142 km surface reach
        };
        sim.Ships.Add(ship);

        sim.Sensors.UpdateContacts();

        Assert.Empty(plane.SeaContacts);
    }

    // --- the pilot's anti-ship side action ----------------------------------------

    [Fact]
    public void A_Strike_Jet_Launches_An_AShM_At_A_Detected_Ship()
    {
        var sim = NewSim();
        var agm = TestData.MissileCatalog().Find("AGM-84D");
        Assert.NotNull(agm);

        var plane = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(agm!, 2), heading: 0); // north, 8 km - above the sea-skim floor
        sim.Aircraft.Add(plane);
        var ship = new Ship(sim.NextId(), 0)
        {
            Name = "Red Frigate", Faction = Faction.Red,
            Pos = new Vec3(20_000, 50_000, 0), Speed = 15, // 30 km north - inside the 120 km launch range
        };
        sim.Ships.Add(ship);

        var sq = new Squadron { Name = "Strike", Faction = Faction.Blue };
        sq.Members.Add(plane);
        var pilot = new Pilot { Aircraft = plane, Squadron = sq };
        sim.AddPilot(pilot);

        // The radar picture: a fresh fix on the ship (the honest-sensing rule - the pilot
        // acts on the estimate, never on truth).
        plane.SeaContacts.Add(new Contact
        {
            TargetId = ship.Id,
            EstimatedPosition = ship.Pos,
            EstimatedVelocity = ship.Velocity,
            Range = 30_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        pilot.Update(sim, 0.1); // the side action runs every tick, like SEAD and bombs

        var m = Assert.Single(sim.Missiles);
        Assert.Equal("AGM-84D", m.Type.Name);
        Assert.Equal(ship.Id, m.TargetId);
        Assert.False(m.Lofting); // the sea-skim profile: it dives to the waterline
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Launch
            && e.Message.Contains("launches AGM-84D at Red Frigate"));

        // The per-ship cooldown: the next tick does not spam a second round.
        pilot.Update(sim, 0.1);
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void A_Jet_Without_An_AShM_Does_Not_Fire_One()
    {
        // The gate is the type's own IsAntiShip flag: an A2A-only jet is not a strike
        // platform - even with a ship right in front of it.
        var sim = NewSim();
        var plane = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4));
        sim.Aircraft.Add(plane);
        var ship = new Ship(sim.NextId(), 0)
        {
            Name = "Red Frigate", Faction = Faction.Red,
            Pos = new Vec3(20_000, 50_000, 0), Speed = 15,
        };
        sim.Ships.Add(ship);

        var sq = new Squadron { Name = "CAP", Faction = Faction.Blue };
        sq.Members.Add(plane);
        var pilot = new Pilot { Aircraft = plane, Squadron = sq };
        sim.AddPilot(pilot);

        plane.SeaContacts.Add(new Contact
        {
            TargetId = ship.Id,
            EstimatedPosition = ship.Pos,
            EstimatedVelocity = ship.Velocity,
            Range = 30_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        pilot.Update(sim, 0.1);

        Assert.Empty(sim.Missiles);
    }
}

/// <summary>
/// I2: the naval-strike canary - the acceptance unit's headline claim as a battle-level
/// end-to-end chain (<see cref="SeadBattleTests"/> is the mould): the strike package
/// detects the surface group with its own radar (<see cref="Aircraft.SeaContacts"/>),
/// launches AGM-84Ds from stand-off, the missiles fly the sea-skim profile, the fuze
/// resolves on a hull, and <b>a ship sinks</b> - while the defended sea area fights
/// back (the ships' area-defence SAMs shoot down jets) and the wreck goes dark.
///
/// <para>This is a Slow full-battle canary (the whole 45k-tick battle) that pins the
/// mechanism on both sides of the exchange, not the aggregate - the aggregate (exactly
/// one hull per battle, the AGM-84D and ship-SAM Pks) is the matrix's job
/// (<see cref="OutcomeDistributionTests"/>). The seed is pinned like every stochastic
/// canary: the sink is a stochastic stack (which hull the salvo commits on, which
/// fuze-reaching shots survive), and a model change that moves the RNG stream re-pins
/// this seed (re-pin on a failure, like the determinism golden). Seed 1000 is a battle
/// where the full chain resolves on both sides: the salvo sinks one hull (the
/// measurement: 100/100 battles sink exactly one), the ships' SAMs kill jets (the
/// attrition side), and the sunken wreck's radar goes dark.</para>
/// </summary>
public class NavalBattleCanary
{
    /// <summary>The pinned battle seed - see the class remark.</summary>
    private const int Seed = 1000;

    [Fact, Trait("Category", "Slow")]
    public void An_AntiShip_Strike_Sinks_A_Ship()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var eng = CanonicalEngagements.Fa18FvSurfaceGroup;
        var sim = eng.CreateScenario(roster, TestData.MissileCatalog(), Seed, TestData.MapLoader()).Build();

        for (var i = 0; i < eng.MaxTicks && !sim.BattleOver; i++)
            sim.Tick(ValidationMatrix.Tick);

        var ashmLaunches = sim.Events.Count(e => e.Type == SimEventType.Launch
            && e.Message.Contains("launches AGM-84D"));
        var samLaunches = sim.Events.Count(e => e.Type == SimEventType.Launch
            && e.Message.Contains("launches SAM at"));
        var shipsSunk = sim.Ships.Count(s => !s.Alive);
        var sunkenShips = sim.Ships.Where(s => !s.Alive).ToList();
        var blueLosses = sim.Aircraft.Count(a => a.Faction == Faction.Blue && !a.Alive);

        Assert.True(ashmLaunches > 0,
            $"naval strike: expected at least one AGM-84D launch (got {ashmLaunches})");
        Assert.True(shipsSunk > 0,
            $"naval strike: expected at least one ship sunk (got {shipsSunk})");
        Assert.All(sunkenShips, s => Assert.Equal(RadarState.Off, s.RadarState));
        Assert.True(samLaunches > 0,
            $"naval strike: expected the area defence to fire (got {samLaunches} ship SAM launches)");
        Assert.True(blueLosses > 0,
            $"naval strike: expected the defended sea area to be lethal (got {blueLosses} Blue losses)");
    }
}
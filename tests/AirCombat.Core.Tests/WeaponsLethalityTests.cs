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
/// W3(b): the fuze consequence - a detonation inside the warhead lethal radius is a
/// kill, outside it wounds; aircraft, ground units, and (I2) ships (J1).
/// </summary>
public class WeaponsLethalityTests
{
    // --- W3(b): the fuze consequence - inside the lethal radius is a kill -------------
    // Before W3(b) every successful fuze roll applied 0.5-0.9 integrity damage, so a
    // single missile hit could never kill a pristine jet - kills came only from second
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

        // 5 m - inside the 15 m lethal radius: the detonation destroys the airframe.
        var outcome = sim.Weapons.ApplyMissileHitOnAircraft(target, 5.0, LethalWarhead(), "TestLauncher");

        Assert.Equal(DamageOutcome.Shootdown, outcome); // a detonation inside the lethal radius must kill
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

        Assert.Equal(DamageOutcome.Shootdown, sim.Weapons.ApplyMissileHitOnAircraft(target, 15.0, LethalWarhead(), "TestLauncher"));
        Assert.False(target.Alive);
    }

    [Fact]
    public void A_Hit_Outside_The_Lethal_Radius_Wounds_A_Pristine_Jet()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(target);

        // 20 m - inside the 25 m fuze but outside the 15 m lethal radius: the wound
        // semantics (0.5-0.9 damage) still apply, so the jet survives one hit.
        var outcome = sim.Weapons.ApplyMissileHitOnAircraft(target, 20.0, LethalWarhead(), "TestLauncher");

        Assert.Equal(DamageOutcome.None, outcome); // a detonation outside the lethal radius wounds, it does not kill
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

        // Any wound (0.5-0.9) on a 0.4-integrity jet is fatal - the attrition path
        // (second hits finishing wounded jets) is unchanged by W3(b).
        var outcome = sim.Weapons.ApplyMissileHitOnAircraft(target, 20.0, LethalWarhead(), "TestLauncher");

        Assert.Equal(DamageOutcome.Shootdown, outcome); // the wound's structural damage finishes the wounded jet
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

        // 20 m with a 15 m lethal radius: the wound semantics - integrity drops, the
        // site survives (a wounded emitter keeps fighting, per the attrition model).
        var killed = sim.Weapons.ApplyMissileHitOnGround(site, 20.0, LethalWarhead(), "TestLauncher");

        Assert.False(killed);
        Assert.True(site.Alive);
        Assert.InRange(site.Integrity, 0.1 - 1e-9, 0.5 + 1e-9);
    }

    // --- I2: ships - the same fuze consequence on a hull ---------------------------
    // A ship carries the structural channel only (no subsystem split): a detonation
    // inside the warhead's lethal radius sinks it outright (the anti-ship effect the
    // warhead class implies against a hull at contact range), outside it the wound
    // semantics apply (0.5-0.9 integrity - a wounded ship keeps steaming and can be
    // finished off, the same honest two-hit economics as a ground unit).

    private static Ship NewShip(BattleSimulation sim, int samMagazine = 8)
    {
        var ship = new Ship(sim.NextId(), samMagazine)
        {
            Name = "Red Frigate",
            Faction = Faction.Red,
            Pos = new Vec3(0, 0, 0),
            Sam = samMagazine > 0 ? MissileTypes.Sam : null,
            MaxMissiles = samMagazine,
            RadarState = samMagazine > 0 ? RadarState.Search : RadarState.Off,
        };
        sim.Ships.Add(ship);
        return ship;
    }

    [Fact]
    public void A_Ship_Hit_Inside_The_Lethal_Radius_Sinks_It()
    {
        var sim = NewSim();
        var ship = NewShip(sim);

        // 5 m - inside the 15 m lethal radius: the detonation sinks the hull.
        var sunk = sim.Weapons.ApplyMissileHitOnShip(ship, 5.0, LethalWarhead(), "TestLauncher");

        Assert.True(sunk, "a detonation inside the lethal radius must sink");
        Assert.False(ship.Alive);
        Assert.Equal(0.0, ship.Integrity, 9);
        Assert.Equal(RadarState.Off, ship.RadarState); // the sunken ship's radar goes dark
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Sunk && e.Message.Contains("Red Frigate"));
    }

    [Fact]
    public void A_Ship_Hit_Outside_The_Lethal_Radius_Wounds()
    {
        var sim = NewSim();
        var ship = NewShip(sim);

        // 20 m with a 15 m lethal radius: the wound semantics - integrity drops, the
        // ship survives (a wounded hull keeps steaming, per the attrition model).
        var sunk = sim.Weapons.ApplyMissileHitOnShip(ship, 20.0, LethalWarhead(), "TestLauncher");

        Assert.False(sunk);
        Assert.True(ship.Alive);
        Assert.InRange(ship.Integrity, 0.1 - 1e-9, 0.5 + 1e-9);
        Assert.Equal(RadarState.Search, ship.RadarState); // a wounded ship keeps its radar
    }

    [Fact]
    public void A_Wounded_Ship_Is_Finished_Off_By_An_Outside_Lethal_Hit()
    {
        var sim = NewSim();
        var ship = NewShip(sim);
        ship.Integrity = 0.4; // already wounded (the attrition regime)

        // Any wound (0.5-0.9) on a 0.4-integrity hull is fatal - second hits finish
        // wounded ships, the same economics as a wounded jet or ground unit.
        var sunk = sim.Weapons.ApplyMissileHitOnShip(ship, 20.0, LethalWarhead(), "TestLauncher");

        Assert.True(sunk);
        Assert.False(ship.Alive);
    }

    [Fact]
    public void A_Sunken_Ship_Is_Not_Damaged_Again()
    {
        var sim = NewSim();
        var ship = NewShip(sim);
        sim.Weapons.ApplyMissileHitOnShip(ship, 5.0, LethalWarhead(), "TestLauncher");
        Assert.False(ship.Alive);

        // The overkill tail: further hits on the wreck are no-ops (the dead-target
        // exemption's counterpart - a sunken ship leaves the living picture).
        var sunk = sim.Weapons.ApplyMissileHitOnShip(ship, 5.0, LethalWarhead(), "TestLauncher");

        Assert.False(sunk);
        Assert.Equal(0.0, ship.Integrity, 9);
        // Exactly one Sunk event - the wreck does not raise a second.
        Assert.Single(sim.Events, e => e.Type == SimEventType.Sunk);
    }
}

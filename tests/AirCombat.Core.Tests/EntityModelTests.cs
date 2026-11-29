using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>Tests the unified <see cref="IEntity"/> model across every entity kind.</summary>
public class EntityModelTests
{
    private static Aircraft TestAircraft(int id = 1) => new(id)
    {
        Callsign = "Test 1",
        Faction = Faction.Blue,
        Model = TestData.Fencer(),
        Loadout = new Loadout(),
        Pos = new Vec3(1_000, 2_000, 8_000),
        Heading = 0.5,
        Speed = 300,
        ClimbRate = 50,
        Bank = 0.3,
        Fuel = 2_000,
    };

    [Fact]
    public void Aircraft_Implements_IEntity()
    {
        var e = (IEntity)TestAircraft();
        Assert.Equal(EntityKind.Aircraft, e.Kind);
        Assert.Equal("Fencer", e.Name); // the airframe name (the callsign is a separate property)
        Assert.Equal(Faction.Blue, e.Faction);
        Assert.Equal(1, e.Id);
        Assert.True(e.Alive);
        Assert.Equal(1.0, e.Integrity, 9);
    }

    [Fact]
    public void Aircraft_Attitude_Maps_To_Bank_Heading_Climb()
    {
        var e = (IEntity)TestAircraft();
        Assert.Equal(0.3, e.Roll, 9);          // roll = bank
        Assert.Equal(0.5, e.Yaw, 9);           // yaw = heading
        Assert.Equal(0.5, e.Heading, 9);       // heading alias
        // pitch = atan2(climb, horizontal speed)
        Assert.Equal(Math.Atan2(50, 300), e.Pitch, 9);
    }

    [Fact]
    public void Aircraft_Airspeed_Is_Total_Velocity()
    {
        var e = (IEntity)TestAircraft();
        var expected = Math.Sqrt(300 * 300 + 50 * 50);
        Assert.Equal(expected, e.Airspeed, 6);
        Assert.Equal(expected, e.Velocity.Length, 6);
    }

    [Fact]
    public void Missile_Implements_IEntity()
    {
        var m = new Missile(7)
        {
            Type = MissileTypes.Ir,
            LauncherId = 1,
            Faction = Faction.Blue,
            Pos = new Vec3(0, 0, 1_000),
            Vel = new Vec3(100, 200, 50),
        };
        var e = (IEntity)m;
        Assert.Equal(EntityKind.Missile, e.Kind);
        Assert.Equal("IR-0007", e.Name);
        Assert.Equal(Faction.Blue, e.Faction);
        Assert.True(e.Alive);
        Assert.Equal(m.Vel.Length, e.Airspeed, 6);
        Assert.Equal(Vec3.HeadingOf(m.Vel), e.Yaw, 9);
    }

    [Fact]
    public void Missile_Fuel_Is_Remaining_Fraction()
    {
        // T2.1: with the energy model, Fuel is the propellant fraction (1 until the burn
        // starts, 0 at burnout). The IR missile's total burn is 6 s, so at Age = 3 s the
        // fuel is half.
        var m = new Missile(7)
        {
            Type = MissileTypes.Ir,
            LauncherId = 1,
            Faction = Faction.Blue,
            Age = 3.0, // halfway through the 6 s burn
        };
        var e = (IEntity)m;
        Assert.Equal(0.5, e.Fuel, 6);
    }

    [Fact]
    public void Fixed_GroundUnit_Is_A_GroundStation()
    {
        var g = new GroundRadar(3)
        {
            Name = "Radar 3",
            Faction = Faction.Red,
            Position = new Vec3(100, 200, 0),
        };
        var e = (IEntity)g;
        Assert.Equal(EntityKind.GroundStation, e.Kind);
        Assert.Equal("Radar 3", e.Name);
        Assert.Equal(Faction.Red, e.Faction);
        Assert.Equal(0, e.Airspeed, 9); // not moving
    }

    [Fact]
    public void Mobile_GroundUnit_Is_A_GroundVehicle()
    {
        var g = new GroundVehicle(4)
        {
            Name = "Truck 4",
            Faction = Faction.Blue,
            Position = new Vec3(100, 200, 0),
            MaxSpeed = 20,
            Speed = 20,
            Heading = 1.0,
        };
        var e = (IEntity)g;
        Assert.Equal(EntityKind.GroundVehicle, e.Kind);
        Assert.Equal(20, e.Airspeed, 9);
        Assert.Equal(1.0, e.Yaw, 9);
    }

    [Fact]
    public void Ship_Implements_IEntity()
    {
        var s = new Ship(5)
        {
            Name = "Frigate 5",
            Faction = Faction.Red,
            Pos = new Vec3(0, 0, 0),
            Heading = Math.PI,
            Speed = 15,
            Fuel = 50_000,
        };
        var e = (IEntity)s;
        Assert.Equal(EntityKind.Ship, e.Kind);
        Assert.Equal("Frigate 5", e.Name);
        Assert.Equal(Faction.Red, e.Faction);
        Assert.Equal(15, e.Airspeed, 9);
        Assert.Equal(Math.PI, e.Yaw, 9);
        Assert.Equal(50_000, e.Fuel, 6);
    }

    [Fact]
    public void Bullet_Implements_IEntity()
    {
        var b = new Bullet(9)
        {
            Faction = Faction.Blue,
            LauncherId = 1,
            Pos = new Vec3(0, 0, 1_000),
            Vel = new Vec3(500, 500, 100),
        };
        var e = (IEntity)b;
        Assert.Equal(EntityKind.Bullet, e.Kind);
        Assert.Equal("GUN-0009", e.Name);
        Assert.Equal(Faction.Blue, e.Faction);
        Assert.Equal(b.Vel.Length, e.Airspeed, 6);
        Assert.Equal(RadarState.Off, e.RadarState);
    }

    [Fact]
    public void ToGeo_Uses_The_Transform()
    {
        var geo = new GeoTransform(10.0, 20.0, 0);
        var a = TestAircraft();
        var e = (IEntity)a;
        var (lat, lon, alt) = e.ToGeo(geo);
        // The aircraft is at local (1000, 2000, 8000).
        Assert.True(lat > 10.0);   // north of the origin
        Assert.True(lon > 20.0);   // east of the origin
        Assert.Equal(8_000, alt, 6);
    }
}

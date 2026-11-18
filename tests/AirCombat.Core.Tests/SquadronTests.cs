using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the squadron: the finger-four formation slots (offset from the leader and
/// rotated by its heading), leader succession when the leader is lost, survivor-based
/// role numbering, order propagation to every surviving member, and wipeout detection.
/// </summary>
public class SquadronTests
{
    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim() => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = 40_000, Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0), RedBase = new Vec3(36_000, 36_000, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos, double heading = 0) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Heading = heading,
        Speed = 300,
        Fuel = 2_000,
    };

    // --- Formation slots ---------------------------------------------------------

    [Fact]
    public void The_Leader_Sits_At_Its_Own_Position()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader);

        var slot = sq.SlotPosition(0, sim);
        Assert.Equal(leader.Pos.X, slot.X, 3);
        Assert.Equal(leader.Pos.Y, slot.Y, 3);
        Assert.Equal(leader.Pos.Z, slot.Z, 3);
    }

    [Fact]
    public void Wingman_Slots_Are_Offset_From_The_Leader()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader);

        // Slot 1's local offset is (220, -60, -90). Facing north (heading 0), local +X
        // is east and local +Y is north, so the slot is 220 m east, 60 m south, 90 m low.
        var slot = sq.SlotPosition(1, sim);
        Assert.Equal(20_000 + 220, slot.X, 1);
        Assert.Equal(20_000 - 60, slot.Y, 1);
        Assert.Equal(8_000 - 90, slot.Z, 1);
    }

    [Fact]
    public void Wingman_Slots_Rotate_With_The_Leaders_Heading()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader);

        var facingNorth = sq.SlotPosition(1, sim);
        leader.Heading = Math.PI / 2; // turn to face east
        var facingEast = sq.SlotPosition(1, sim);

        // The slot lives in the leader's local frame, so it moves when the leader turns.
        Assert.NotEqual(facingNorth.X, facingEast.X, 1);
        Assert.NotEqual(facingNorth.Y, facingEast.Y, 1);
    }

    // --- Leader succession -------------------------------------------------------

    [Fact]
    public void The_Leader_Is_The_First_Surviving_Member()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(b);

        Assert.Same(a, sq.Leader); // a is first

        a.Alive = false; // a is destroyed
        Assert.Same(b, sq.Leader); // b succeeds to the lead
    }

    [Fact]
    public void Roles_Renumber_When_The_Leader_Is_Lost()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900));
        var c = NewAircraft(sim, Faction.Blue, new Vec3(19_700, 20_000, 7_900));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(b); sq.Members.Add(c);

        Assert.Equal(0, sq.RoleOf(a));
        Assert.Equal(1, sq.RoleOf(b));
        Assert.Equal(2, sq.RoleOf(c));

        a.Alive = false; // the leader is lost; the survivors renumber
        Assert.Equal(0, sq.RoleOf(b));
        Assert.Equal(1, sq.RoleOf(c));
    }

    // --- Order propagation -------------------------------------------------------

    [Fact]
    public void SetOrder_Notifies_Every_Surviving_Members_Pilot()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900));
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(b);
        var pa = new Pilot { Aircraft = a, Squadron = sq };
        var pb = new Pilot { Aircraft = b, Squadron = sq };
        sim.AddPilot(pa); sim.AddPilot(pb);

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Rtb });

        Assert.Equal(PilotState.Rtb, pa.State);
        Assert.Equal(PilotState.Rtb, pb.State);
    }

    // --- Wipeout -----------------------------------------------------------------

    [Fact]
    public void A_Squadron_Is_Wiped_Out_When_No_Members_Survive()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);

        Assert.False(sq.IsWipedOut);
        Assert.NotNull(sq.Leader);

        a.Alive = false;
        Assert.True(sq.IsWipedOut);
        Assert.Null(sq.Leader);
    }
}

using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Squadrons;

public enum OrderKind { Engage, Move, Escort, Hold, Rtb }

/// <summary>A general command issued to a squadron by the player.</summary>
public sealed class SquadronOrder
{
    public OrderKind Kind { get; set; } = OrderKind.Hold;
    public int? TargetId { get; set; }
    public int? EscortId { get; set; }
    public Vec3? Point { get; set; }
}

/// <summary>
/// A group of aircraft flying a formation under one leader. The player issues general
/// orders to the squadron; the leader executes and wingmen follow the formation.
/// </summary>
public sealed class Squadron
{
    public required string Name { get; init; }
    public required Faction Faction { get; init; }
    public List<Aircraft> Members { get; } = new();
    public SquadronOrder Order { get; private set; } = new();
    public bool WipeoutReported { get; set; }

    /// <summary>The current leader (first surviving member).</summary>
    public Aircraft? Leader => Members.FirstOrDefault(m => m.Alive);

    public bool IsWipedOut => !Members.Any(m => m.Alive);

    /// <summary>Formation slot index of an aircraft among the survivors (0 = leader).</summary>
    public int RoleOf(Aircraft a)
    {
        var i = 0;
        foreach (var m in Members)
        {
            if (!m.Alive) continue;
            if (m.Id == a.Id) return i;
            i++;
        }
        return 0;
    }

    /// <summary>Apply a new order to every surviving member.</summary>
    public void SetOrder(BattleSimulation sim, SquadronOrder order)
    {
        Order = order;
        foreach (var m in Members)
        {
            if (!m.Alive) continue;
            var pilot = sim.GetPilot(m.Id);
            if (pilot != null) pilot.OnNewOrder(sim);
        }
        sim.RaiseEvent(SimEventType.Order, $"{Name} ordered {order.Kind}");
    }

    /// <summary>
    /// World-space position of a formation slot, relative to the current leader.
    /// Finger-four: leader, two wingmen abreast-and-low, one trailing low.
    /// </summary>
    public Vec3 SlotPosition(int role, BattleSimulation sim)
    {
        var leader = Leader;
        if (leader == null) return Vec3.Zero;

        var off = SlotOffset(role);
        var h = leader.Heading;
        var x = leader.Pos.X + off.X * Math.Cos(h) + off.Y * Math.Sin(h);
        var y = leader.Pos.Y - off.X * Math.Sin(h) + off.Y * Math.Cos(h);
        return new Vec3(x, y, Math.Max(100, leader.Altitude + off.Z));
    }

    private static Vec3 SlotOffset(int role) => role switch
    {
        0 => new Vec3(0, 0, 0),
        1 => new Vec3(220, -60, -90),
        2 => new Vec3(-220, -60, -90),
        _ => new Vec3(0, -400, -180),
    };
}

using AirCombat.Core.Entities;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Target resolution for a missile (J1): its id names an aircraft, else a ground unit
/// (a SAM site), else a ship (I2) - the lookup that lets an anti-ship missile kill a
/// surface target. Pure state reads, so determinism is unaffected.
/// </summary>
internal static class MissileTargets
{
    /// <summary>
    /// Resolve a missile's target id to the entity it names: an aircraft, else a ground
    /// unit (a SAM site), else a ship (I2), else null (the id is stale - the target was
    /// destroyed and the id was never reused, or the missile has no target).
    /// </summary>
    internal static IEntity? Of(BattleSimulation sim, Missile m) =>
        m.TargetId is { } id ? ById(sim, id) : null;

    internal static IEntity? ById(BattleSimulation sim, int id)
    {
        var aircraft = sim.GetAircraft(id);
        if (aircraft is not null) return aircraft;
        var ground = sim.GetGroundUnit(id);
        if (ground is not null) return ground;
        return sim.GetShip(id);
    }
}

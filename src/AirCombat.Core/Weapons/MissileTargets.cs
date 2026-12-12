using AirCombat.Core.Entities;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Target resolution for a missile (J1): its id names an aircraft, else a ground unit
/// (a SAM site) — the lookup that lets an anti-radiation missile kill a ground emitter.
/// Pure state reads, so determinism is unaffected.
/// </summary>
internal static class MissileTargets
{
    /// <summary>
    /// Resolve a missile's target id to the entity it names: an aircraft, else a ground
    /// unit (a SAM site), else null (the id is stale — the target was destroyed and the
    /// id was never reused, or the missile has no target).
    /// </summary>
    internal static IEntity? Of(BattleSimulation sim, Missile m) =>
        m.TargetId is { } id ? ById(sim, id) : null;

    internal static IEntity? ById(BattleSimulation sim, int id)
    {
        var aircraft = sim.GetAircraft(id);
        return aircraft ?? (IEntity?)sim.GetGroundUnit(id);
    }
}

using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Squadrons;

/// <summary>The kinds of general orders a player can issue to a squadron.</summary>
public enum OrderKind
{
    /// <summary>Engage the target (air-to-air combat).</summary>
    Engage,
    /// <summary>Move to a point.</summary>
    Move,
    /// <summary>Escort another aircraft.</summary>
    Escort,
    /// <summary>Hold position (the default).</summary>
    Hold,
    /// <summary>Return to base.</summary>
    Rtb,
}

/// <summary>A general command issued to a squadron by the player.</summary>
public sealed class SquadronOrder
{
    /// <summary>What the order is (defaults to Hold).</summary>
    public OrderKind Kind { get; set; } = OrderKind.Hold;
    /// <summary>The id of the target aircraft (for Engage), or null.</summary>
    public int? TargetId { get; set; }
    /// <summary>The id of the aircraft to escort (for Escort), or null.</summary>
    public int? EscortId { get; set; }
    /// <summary>The destination point (for Move), or null.</summary>
    public Vec3? Point { get; set; }
}

/// <summary>
/// A squadron's rules of engagement (I3): when its pilots may release weapons. The ROE is
/// read together with a contact's <see cref="Sensors.Identification"/> at the weapons gates
/// — it is the doctrine that decides whether an unidentified or non-combatant contact is
/// engaged. Defaults to <see cref="HostilesOnly"/>, the discipline every existing scenario
/// flies under.
/// </summary>
public enum Roe
{
    /// <summary>
    /// Fire only on confirmed hostiles (the default). Friendly, unknown, and civilian
    /// contacts are held — the discipline every existing scenario flies under, so the ROE
    /// gate is inert for them.
    /// </summary>
    HostilesOnly,
    /// <summary>
    /// Fire at will on anything not positively identified as friendly, as well as on
    /// hostiles — the permissive ROE that can produce a blue-on-blue or civilian engagement
    /// (and the Fratricide / ROE-violation events that log it).
    /// Identified friendlies are still held: you do not shoot your own wingmen on a known
    /// track, so the fratricide path runs through unknown / civilian contacts.
    /// </summary>
    WeaponsFree,
}

/// <summary>
/// A group of aircraft flying a formation under one leader. The player issues general
/// orders to the squadron; the leader executes and wingmen follow the formation.
/// </summary>
public sealed class Squadron
{
    /// <summary>Squadron name (used to derive the aircraft callsigns).</summary>
    public required string Name { get; init; }
    /// <summary>Which side the squadron fights for.</summary>
    public required Faction Faction { get; init; }
    /// <summary>
    /// The squadron's rules of engagement (I3). Defaults to <see cref="Roe.HostilesOnly"/>
    /// — fire only on confirmed hostiles, the discipline every existing scenario flies under.
    /// A scenario can set <see cref="Roe.WeaponsFree"/> to model a permissive ROE.
    /// </summary>
    public Roe Roe { get; init; } = Roe.HostilesOnly;
    /// <summary>The squadron's aircraft (leader first).</summary>
    public List<Aircraft> Members { get; } = new();
    /// <summary>The current order (defaults to Hold).</summary>
    public SquadronOrder Order { get; private set; } = new();
    /// <summary>The built-in default combat altitude (meters) when a spec doesn't set one.</summary>
    public const double DefaultCombatAltitude = 5_000;
    /// <summary>
    /// The preferred combat altitude (meters) this squadron holds during engagement. A jet
    /// that bleeds below it (from combat-turn energy bleed) climbs back up, so the fight is
    /// held at a realistic altitude instead of skimming the deck. Resolved from the scenario
    /// spec (or the built-in default) at construction.
    /// </summary>
    public double CombatAltitude { get; init; } = DefaultCombatAltitude;
    /// <summary>Whether the wipeout has already been reported (so it is reported once).</summary>
    public bool WipeoutReported { get; set; }
    /// <summary>
    /// The enemy contacts this squadron has already called out (by any member). A contact
    /// is called out once per battle: the first pilot to detect it makes the call, and the
    /// rest of the squadron (who see the same contact via the data link) stay silent.
    /// Grow-only, so a contact that leaves the picture and reappears is not re-called-out.
    /// </summary>
    public HashSet<int> ReportedContacts { get; } = new();

    /// <summary>The current leader (first surviving member).</summary>
    public Aircraft? Leader => Members.FirstOrDefault(m => m.Alive);

    /// <summary>
    /// The nearest enemy contact in the squadron leader's sensor picture (by range), or
    /// null if the squadron has no leader or the leader sees no contacts. Shared by the
    /// terminal and web front-ends for the "engage nearest" order (Q7: this was duplicated
    /// verbatim in both).
    /// </summary>
    public Vec3? NearestContactPoint()
    {
        var leader = Leader;
        if (leader == null) return null;

        Vec3? best = null;
        var bestD = double.MaxValue;
        foreach (var c in leader.Contacts)
            if (c.Range < bestD) { bestD = c.Range; best = c.EstimatedPosition; }
        return best;
    }

    /// <summary>Whether every member is destroyed.</summary>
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
        // M1: the wingman-orders channel lands in the player-input log (skipped before the
        // first tick — the scenario's initial orders are part of the scenario — and during
        // replay application; see BattleSimulation.RecordOrderInput).
        sim.RecordOrderInput(this, order);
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
        return new Vec3(x, y, Math.Max(CombatAltitude, leader.Altitude + off.Z));
    }

    private static Vec3 SlotOffset(int role) => role switch
    {
        0 => new Vec3(0, 0, 0),
        1 => new Vec3(220, -60, -90),
        2 => new Vec3(-220, -60, -90),
        _ => new Vec3(0, -400, -180),
    };
}

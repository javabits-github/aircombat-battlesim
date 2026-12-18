using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Anti-radiation employment (J1): the ARM release (T3.2(c)) and the seeker's emitter
/// logic - who radiates, whether the target is a clean beacon, and the per-tick
/// SAM-first re-selection. Pure state reads (a stable snapshot scan), so determinism
/// is unaffected. Extracted from <see cref="WeaponsSystem"/>.
/// </summary>
internal sealed class AntiRadiation
{
    private readonly BattleSimulation _sim;

    internal AntiRadiation(WeaponsSystem weapons) => _sim = weapons.Sim;

    /// <summary>
    /// Launch an ARM (air-launched anti-radiation missile, T3.2(c)) at a ground emitter, if
    /// the launcher carries one and the emitter is within the ARM's launch envelope. The fire
    /// gate and the initial aim use the RWR's <i>estimated</i> emitter position (honest
    /// sensing) - the pilot never reads the emitter's true state. The ARM is fire-and-forget:
    /// its seeker homes on the emitter's own radiation (and re-selects the best emitter each
    /// tick), so there is no midcourse guidance and no no-escape-range gate - the seeker, not
    /// the launcher's radar, tracks the target.
    /// </summary>
    public bool TryLaunchArm(Aircraft launcher, int emitterId, Vec3 emitterEstimate, MissileType type)
    {
        if (!type.IsAntiRadiation) return false; // only an anti-radiation type is an ARM
        var emitter = _sim.GetGroundUnit(emitterId);
        if (emitter is not { Alive: true } || emitter.Faction == launcher.Faction) return false;
        if (!launcher.Alive) return false;
        if (launcher.Loadout.Count(type) <= 0) return false;
        if (!launcher.MissilesServiceable) return false; // T4.3(c): a wounded jet's launch systems are dead (as in TryLaunchMissile)

        var dist = (emitterEstimate - launcher.Pos).Length;
        if (dist < 100) return false; // too close to launch
        if (dist > type.LaunchRange) return false;
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(emitterEstimate - launcher.Pos) - launcher.Heading));
        if (aspect > type.MaxAspect) return false;

        launcher.Loadout.Consume(type);

        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = emitterId,
            OriginalTargetId = emitterId,
            LaunchTargetId = emitterId,
            Pos = launcher.Pos,
            Vel = (emitterEstimate - launcher.Pos).Normalized * type.Speed,
            LaunchSpeed = type.Speed, // the ARM flies its own speed (fire-and-forget; no inherited velocity in this model)
            LaunchRange = (emitter.Pos - launcher.Pos).Length, // the true launcher-to-emitter range at launch (the gate used the RWR estimate)
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} launches {type.Name} at {emitter.Name}");
        return true;
    }


    // --- T3.2(c): anti-radiation seeking (home-on-jam + ARM/SEAD) ---------------------
    // A missile's target id resolves to an aircraft OR a ground unit. A normal missile
    // always targets an aircraft (the ground lookup then returns null and every code path
    // behaves exactly as before); an anti-radiation missile (an ARM) can target a ground
    // emitter, which is what lets one kill a SAM site.

    /// <summary>
    /// Whether an entity is currently a <b>radiating emitter</b> - transmitting
    /// electromagnetic energy a passive receiver can home on:
    /// <list type="bullet">
    /// <item>An <b>aircraft</b> radiates while its radar is on (emission control, T2.4b)
    /// or its jammer is transmitting (T3.2(b)).</item>
    /// <item>A <b>ground unit</b> with a radar (a SAM site's fire-control radar or an
    /// early-warning radar) radiates continuously while operational - ground radars do not
    /// switch off; the sensor system holds them in Search/Track and only sets them Off when
    /// they are destroyed (mirrors the emission discipline in <c>BuildRwrPictures</c>, plus
    /// the jammer term for aircraft).</item>
    /// </list>
    /// Ships and projectiles are not emitters in this model. Pure function of state (no
    /// RNG), so it is safe to call every tick without disturbing determinism.
    /// </summary>
    private bool IsRadiating(IEntity e) => e switch
    {
        Aircraft a => a.Alive && (a.RadarOn || _sim.GetEwSuite(a.Id) is { Jamming: true }),
        GroundUnit g => g.RadarState != RadarState.Off,
        _ => false,
    };

    /// <summary>
    /// Whether the missile's anti-radiation channel has a <b>clean beacon</b> on its
    /// target (T3.2(c)): a strong, bright emitter the seeker locks onto tightly (a fixed,
    /// range-independent error) instead of the noisy RCS return that degrades with
    /// distance.
    /// <list type="bullet">
    /// <item>A <b>ground-launched</b> anti-radiation missile (a SAM): the target's
    /// <i>jammer</i>, while it transmits, is the beacon - <b>home-on-jam</b>. The target's
    /// own radar does not count: an aircraft with its radar on already presents a strong
    /// RCS return to the active seeker, so the anti-radiation channel adds value only
    /// against the much brighter jammer. (No range gate: within the SAM's engagement
    /// envelope the jammer signal is far above the passive channel's noise floor.)</item>
    /// <item>An <b>air-launched</b> ARM: any radiating emitter is a clean beacon - the
    /// seeker exists to home on emitters.</item>
    /// </list>
    /// A normal (non-anti-radiation) seeker never beacons.
    /// </summary>
    internal bool IsBeacon(Missile m, IEntity target)
    {
        if (!m.Type.IsAntiRadiation) return false;
        if (m.LauncherIsGround)
            return target is Aircraft a && a.Model.JammerRange > 0
                && _sim.GetEwSuite(a.Id) is { Jamming: true };
        return IsRadiating(target);
    }

    /// <summary>
    /// ARM target selection (T3.2(c)): keep the current target while it is still a live
    /// opposing emitter; otherwise re-select the best radiating emitter in seeker range -
    /// SAM sites first (the priority SEAD targets), then other emitters (early-warning
    /// radars, radiating aircraft), nearest within a tier. With no emitter in range the
    /// missile goes dark (TargetId null) and coasts until one appears or its fuel runs
    /// out. Pure function of state (a fixed scan of <see cref="BattleSimulation.AllEntities"/>,
    /// whose snapshot order is stable) - no RNG, so determinism holds.
    /// </summary>
    internal void UpdateArmTarget(Missile m)
    {
        var current = MissileTargets.Of(_sim, m);
        if (current is { Alive: true } c && c.Faction != m.Faction && IsRadiating(c))
            return; // still a live opposing emitter - keep it

        int? bestId = null;
        var bestScore = double.MaxValue;
        foreach (var e in _sim.AllEntities)
        {
            if (!e.Alive || e.Faction == m.Faction) continue;
            if (!IsRadiating(e)) continue;
            var dist = (e.Pos - m.Pos).Length;
            if (dist > m.Type.SeekerRange) continue;
            // SAM sites are the priority SEAD targets; other emitters next; nearest within a tier.
            var score = (e is Ground.SamSite ? 0.0 : 1e6) + dist;
            if (score < bestScore)
            {
                bestScore = score;
                bestId = e.Id;
            }
        }

        if (bestId == m.TargetId) return; // unchanged (covers "no emitter in range")
        m.TargetId = bestId;
        m.OriginalTargetId = bestId;
        if (bestId.HasValue)
            m.SeekerTrack = null; // a fresh track on the new emitter (a stale one would steer wildly)
    }

}

using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Bomb employment and ballistics (J1): the C5 release, the gravity-only fly-out (the
/// pilot's closed-form release solution predicts the same parabola), and the impact-fuze
/// detonation with its blast-radius area damage. Extracted from <see cref="WeaponsSystem"/>.
/// </summary>
internal sealed class Bombs
{
    private readonly WeaponsSystem _weapons;
    private readonly BattleSimulation _sim;

    internal Bombs(WeaponsSystem weapons)
    {
        _weapons = weapons;
        _sim = weapons.Sim;
    }

    /// <summary>
    /// Release a bomb (C5) at an enemy ground target, if the launcher carries one. The
    /// bomb is unguided: it inherits the release aircraft's velocity and falls
    /// ballistically (see <see cref="StepBomb"/>), detonating on impact over the ground
    /// units within its blast radius. The target id is bookkeeping only (the shot record's
    /// intended target) - the bomb does not home on it. The release decision - whether the
    /// ballistic solution actually lands on the target - is the pilot's (the CCIP-style
    /// gate in <c>PilotWeaponEmployment.TryBomb</c>); this is the delivery side of it.
    /// </summary>
    public bool TryDropBomb(Aircraft launcher, int targetId, MissileType type)
    {
        if (!type.IsBomb) return false; // only a bomb type is a bomb
        var target = _sim.GetGroundUnit(targetId);
        if (target is not { Alive: true } || target.Faction == launcher.Faction) return false;
        if (!launcher.Alive) return false;
        if (launcher.Loadout.Count(type) <= 0) return false;
        if (!launcher.MissilesServiceable) return false; // T4.3(c): a wounded jet's stores-release systems are dead (as in TryLaunchArm/TryLaunchMissile)

        launcher.Loadout.Consume(type);

        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = targetId,
            OriginalTargetId = targetId,
            LaunchTargetId = targetId,
            Pos = launcher.Pos,
            // A bomb inherits the release aircraft's velocity (a gravity-delivered store:
            // no motor of its own - the type declares no speed).
            Vel = launcher.Velocity,
            LaunchSpeed = launcher.Speed,
            LaunchRange = (target.Pos - launcher.Pos).Length, // the true release-to-target range at release
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} releases {type.Name} at {target.Name}");
        return true;
    }

    // --- C5: bombs - gravity-delivered area weapons ---------------------------------

    /// <summary>
    /// Step a bomb in flight (C5): a pure ballistic fall under gravity - no thrust, no
    /// guidance, no drag (a documented simplification: the release solution the pilot
    /// computes predicts the same gravity-only parabola, so the gate and the fly-out
    /// agree exactly). The trapezoidal position update is exact for constant
    /// acceleration, so the flight matches the closed-form release prediction to the
    /// metre - the CCIP-style gate is tight and self-consistent by construction.
    ///
    /// <para>A bomb has two resolution events and nothing else: terrain impact (the
    /// impact fuze detonates it - <see cref="DetonateBomb"/>) or leaving the battle area
    /// (lost). There is no range expiry (the fall ends at the ground) and no proximity
    /// fuse (the impact fuze <i>is</i> the fuze).</para>
    /// </summary>
    internal void StepBomb(Missile m, double dt)
    {
        // Exact for constant gravity: the position gets the half-step gravity term, the
        // velocity the full one (the trapezoidal form - the same parabola the release
        // solution solves in closed form).
        m.Pos = m.Pos + m.Vel * dt + new Vec3(0, 0, -0.5 * FlightModel.G * dt * dt);
        m.Vel = m.Vel + new Vec3(0, 0, -FlightModel.G * dt);

        // Impact fuze: striking the ground detonates the bomb (C5: the DEAD delivery -
        // area damage to the enemy ground units within the blast radius).
        if (m.Pos.Z <= _sim.Area.Terrain.HeightAt(m.Pos.X, m.Pos.Y))
        {
            DetonateBomb(m);
            return;
        }

        // X13 (as for missiles): a bomb that leaves the battle area is lost - no
        // detonation, just a spent release.
        if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
        {
            m.State = MissileState.Dead;
            _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {_weapons.LauncherName(m)} left the battle area");
            _weapons.Shots.RecordShot(m, ShotOutcome.LeftArea, null);
        }
    }

    /// <summary>
    /// The bomb's impact-fuze detonation (C5): area damage. Every living enemy ground
    /// unit within the blast radius (<see cref="MissileType.EffectiveLethalRadius"/>)
    /// takes a terminal-Pk roll scaled by its distance from the impact - the same
    /// miss-distance lethality model as a direct hit (full effect at the impact point,
    /// half at the edge of the radius), so a cluster's wide pattern forgives a loose
    /// impact and a direct Mk-82 hit does not. Under the current ground-damage semantics
    /// (W3(b): a hit inside the lethal radius is a kill) a successful roll destroys the
    /// unit; the <c>damaged</c>/<c>killed</c> split keeps the record honest if the wound
    /// semantics ever diverge.
    ///
    /// <para>The shot records the best consequence across the blast: a kill if any unit
    /// was destroyed, a damaging hit if any roll landed without killing, and a miss
    /// otherwise - the bomb detonated where nothing could be hurt (the honest outcome of
    /// a release whose target drove out of the pattern, or a dud warhead).</para>
    /// </summary>
    private void DetonateBomb(Missile m)
    {
        m.State = MissileState.Dead;
        var impact = m.Pos;
        var radius = m.Type.EffectiveLethalRadius;
        var damaged = false;
        var killed = false;
        var maxDamage = 0.0;
        foreach (var e in _sim.AllEntities)
        {
            if (e is not GroundUnit g || !g.Alive || g.Faction == m.Faction) continue;
            var dist = (g.Pos - impact).Length;
            if (dist > radius) continue; // outside the blast - untouched
            var pk = _weapons.Lethality.TerminalPkStatic(m, dist);
            if (_sim.Rng.NextDouble() < pk)
            {
                damaged = true;
                // The structural damage this unit absorbed - the Integrity delta across
                // the hit (the blast's max single-unit damage is the record's damage
                // column, the same "best consequence" semantics as the outcome below).
                var before = g.Integrity;
                if (_weapons.Lethality.ApplyMissileHitOnGround(g, dist, m.Type, _weapons.LauncherName(m)))
                    killed = true;
                maxDamage = Math.Max(maxDamage, Math.Max(0.0, before - g.Integrity));
            }
        }

        if (damaged)
            _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} detonated on impact");
        else
            _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} detonated on impact — nothing in the blast");
        // The closest-approach field carries the release's delivery error - the distance
        // from the impact point to the intended target (whatever its state: the blast may
        // have destroyed it) - for diagnosis.
        var intended = m.TargetId is { } tid ? _sim.GetGroundUnit(tid) : null;
        var deliveryError = intended is null ? (double?)null : (intended.Pos - impact).Length;
        _weapons.Shots.RecordShot(m, killed ? ShotOutcome.Kill : damaged ? ShotOutcome.Hit : ShotOutcome.Miss,
            deliveryError, damage: maxDamage > 0 ? maxDamage : null);
    }

}

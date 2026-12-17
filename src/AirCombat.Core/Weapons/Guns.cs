using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Gun employment (J1): the honest gun fire gate, the per-shooter fire-rate
/// accumulator, the projectile spawn (W5 aim error), and the swept hit resolution
/// (C2 marginal-hit damage). Extracted from <see cref="WeaponsSystem"/>, which keeps the
/// public surface as delegations.
/// </summary>
internal sealed class Guns
{
    private readonly WeaponsSystem _weapons;
    private readonly BattleSimulation _sim;

    /// <summary>Per-shooter fractional gun fire-rate accumulator (avoids rounding bias).</summary>
    private readonly Dictionary<int, double> _gunAccum = new();

    internal Guns(WeaponsSystem weapons)
    {
        _weapons = weapons;
        _sim = weapons.Sim;
    }

    /// <summary>
    /// Gun attack: if the target is in range and aspect, fire real projectile rounds
    /// (each a <see cref="Bullet"/> dynamic object) at the weapon's fire rate. Skill
    /// shapes the aim error; a round only scores if its flight path actually reaches the
    /// target - a true projectile model, not instant hit. Returns whether any rounds were
    /// actually fired this call (so the pilot can announce the start of a gun attack).
    /// </summary>
    public bool FireGuns(Aircraft shooter, Contact targetContact, double dt)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is not { Alive: true }) return false;
        if (!shooter.Alive || shooter.Loadout.GunAmmo <= 0) return false;
        // I3: with the IFF model on, the squadron's rules of engagement decide (on the
        // identification the shooter's own picture carries); with it off (the default - every
        // existing battle) the bare faction gate stands, byte-for-byte the pre-I3 check.
        if (_sim.IffEnabled)
        {
            if (!_sim.RoePermits(shooter, targetContact)) return false;
        }
        else if (shooter.Faction == target.Faction)
        {
            return false; // no friendly fire
        }

        const double maxRange = 1_500;
        const double maxAspect = 0.55; // ~31°

        // Envelope on the sensor estimate (honest), not the true position/aspect.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - shooter.Pos).Length;
        if (dist > maxRange || dist < 50) return false;
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - shooter.Pos) - shooter.Heading));
        if (aspect > maxAspect) return false;

        var accuracy = shooter.Skill * (1.0 - aspect / maxAspect) * (1.0 - 0.4 * dist / maxRange);

        // The gun's cyclic rate (rounds/s): the airframe's spec (T4.2b), or the generic
        // gun's 20, scaled by damage (T4.3c: EffectiveGunRate - a jammed gun mount fires
        // slower on the same 0.5-floor damage ramp as the sensor suite); accumulated so
        // fractional rounds carry over.
        var acc = (_gunAccum.TryGetValue(shooter.Id, out var a) ? a : 0.0) + shooter.EffectiveGunRate * dt;
        var rounds = (int)acc;
        _gunAccum[shooter.Id] = acc - rounds;
        rounds = Math.Min(rounds, shooter.Loadout.GunAmmo);
        if (rounds <= 0) return false;

        shooter.Loadout.GunAmmo -= rounds;
        for (var i = 0; i < rounds; i++)
            SpawnBullet(shooter, target, targetContact, accuracy);
        // I3: gun fire at a contact that is not a confirmed hostile is logged as an ROE
        // violation - permitted under a weapons-free ROE, but worth auditing. Only when the
        // IFF model is on; off, every contact is an enemy.
        if (_sim.IffEnabled && targetContact.Identification != Identification.Hostile)
            _sim.RaiseEvent(SimEventType.RoeViolation,
                $"{shooter.Callsign} fired guns at {target.Callsign} — not a confirmed hostile");
        return true;
    }

    private void SpawnBullet(Aircraft shooter, Aircraft target, Contact targetContact, double accuracy)
    {
        var model = shooter.Model;
        var bulletSpeed = model.EffectiveMuzzleVelocity;
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - shooter.Pos).Length;
        var tGo = dist / bulletSpeed;

        // Lead the (estimated) target to where it will be when the round arrives.
        var aim = estPos + targetContact.EstimatedVelocity * tGo;

        // Aim error (W5): the sight cone - worse with distance and low skill, its
        // coefficient the gun's own (T4.2b: muzzle velocity and mounting shape it) -
        // plus the lead error: the aim point is tGo seconds ahead, and the target's
        // maneuvering during that flight displaces the impact point ~1/2*a*tGo^2, so the
        // error degrades super-linearly with range, the way real gunnery does (the
        // WWII gun-Pk suspect, docs/validation.md). See GunPhysics.AimError.
        var err = GunPhysics.AimError(dist, accuracy, model.DispersionFactor, bulletSpeed);
        aim += new Vec3(
            (_sim.Rng.NextDouble() * 2 - 1) * err,
            (_sim.Rng.NextDouble() * 2 - 1) * err,
            (_sim.Rng.NextDouble() * 2 - 1) * err * 0.5);

        var dir = (aim - shooter.Pos).Normalized;
        _sim.Bullets.Add(new Bullet(_sim.NextId())
        {
            Faction = shooter.Faction,
            LauncherId = shooter.Id,
            TargetId = target.Id,
            Pos = shooter.Pos + dir * 10, // muzzle
            Vel = dir * bulletSpeed,
            Lifetime = Math.Max(0.5, dist / bulletSpeed + 0.5),
            Damage = model.RoundDamage,
        });
    }

    /// <summary>
    /// Advance all live gun rounds: fly, expire, and resolve hits (swept). A round that
    /// passes within the <see cref="GunPhysics.SweepRadius"/> of a target deals its damage
    /// scaled by the <see cref="GunPhysics.MarginalHitFactor"/> (C2: full inside the lethal
    /// radius, tapering to zero at the sweep edge).
    /// </summary>
    public void StepBullets(double dt)
    {
        foreach (var b in _sim.Bullets)
        {
            if (!b.Alive) continue;
            b.Age += dt;
            var prev = b.Pos;
            b.Pos = b.Pos + b.Vel * dt;

            // X13: a round that strikes the ground or leaves the battle area is gone
            // (projectiles previously ignored terrain and map bounds).
            if (b.Pos.Z <= _sim.Area.Terrain.HeightAt(b.Pos.X, b.Pos.Y))
            {
                b.Alive = false;
                _weapons.Shots.RecordShot(b, ShotOutcome.TerrainImpact, null);
                continue;
            }
            if (b.Pos.X < 0 || b.Pos.X > _sim.Area.Width || b.Pos.Y < 0 || b.Pos.Y > _sim.Area.Depth)
            {
                b.Alive = false;
                _weapons.Shots.RecordShot(b, ShotOutcome.LeftArea, null);
                continue;
            }

            if (b.Age > b.Lifetime)
            {
                b.Alive = false;
                _weapons.Shots.RecordShot(b, ShotOutcome.Expired, null);
                continue;
            }

            var target = b.TargetId.HasValue ? _sim.GetAircraft(b.TargetId.Value) : null;
            if (target is not { Alive: true }) continue;

            // Swept proximity: the round's path segment this tick vs the target.
            var dist = WeaponsGeometry.PointToSegment(target.Pos, prev, b.Pos);
            if (dist < GunPhysics.SweepRadius)
            {
                b.Alive = false;
                var source = _sim.GetAircraft(b.LauncherId)?.Callsign ?? "?";
                // I3: a round that hits an aircraft of its own coalition is blue-on-blue
                // (fratricide) - the consequence of gunnery at an unknown / civilian contact
                // under a weapons-free ROE. Only when the IFF model is on (off, guns only ever
                // target the other coalition, so this never fires).
                if (_sim.IffEnabled && b.Faction == target.Faction)
                    _sim.RaiseEvent(SimEventType.Fratricide,
                        $"gun fire from {source} hit {target.Callsign} — friendly fire (same coalition)");
                // C2: marginal-hit damage - the round's damage scales with how close its
                // path actually came: full inside the lethal radius, tapering linearly to
                // zero at the sweep edge (the old model dealt the full round damage for
                // every path within the sweep - the documented WWII gun-Pk lever).
                var damage = b.Damage * GunPhysics.MarginalHitFactor(dist);
                // The target was alive (checked above). The outcome kind decides the record:
                // a shoot-down (structural kill) is a Kill; a mission kill - the round crossing
                // the pilot / flight-controls subsystem - is a crash, not a shoot-down, so it
                // records as a Hit (the mission-kill accounting fix, 2026-12-16). This keeps the
                // kill-event stream and the kill shot records in agreement.
                var outcome = _weapons.Lethality.ApplyDamage(target, damage, source);
                _weapons.Shots.RecordShot(b, outcome == DamageOutcome.Shootdown ? ShotOutcome.Kill : ShotOutcome.Hit, dist);
            }
        }

        _sim.Bullets.RemoveAll(b => !b.Alive);
    }

}

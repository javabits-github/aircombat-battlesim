using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Handles live missiles (launch, guidance, countermeasures, proximity fuse) and gun
/// attacks. Data-driven: behaviour comes from <see cref="MissileType"/>.
/// </summary>
public sealed class WeaponsSystem
{
    private readonly BattleSimulation _sim;

    /// <summary>Per-shooter fractional gun fire-rate accumulator (avoids rounding bias).</summary>
    private readonly Dictionary<int, double> _gunAccum = new();

    /// <summary>
    /// How long (s) the seeker may lose the target before its track is considered stale
    /// and re-acquired from scratch on re-entry (L15).
    /// </summary>
    private const double StaleTrackGap = 1.0;

    /// <summary>Create the weapons system for a battle.</summary>
    public WeaponsSystem(BattleSimulation sim) => _sim = sim;

    /// <summary>
    /// Launch a missile if the target is in envelope and the weapon is available. The
    /// fire gate uses the sensor <paramref name="targetContact"/> (estimated position /
    /// aspect) so the decision and the gate agree and neither reads the true state.
    /// </summary>
    public bool TryLaunchMissile(Aircraft launcher, Contact targetContact, MissileType type)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is not { Alive: true } || target.Faction == launcher.Faction) return false;
        if (!launcher.Alive) return false;
        if (launcher.Loadout.Count(type) <= 0) return false;

        // Fire gate on the sensor estimate (honest), not the true position/aspect.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - launcher.Pos).Length;
        if (dist > type.LaunchRange || dist < 100) return false;
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - launcher.Pos) - launcher.Heading));
        if (aspect > type.MaxAspect) return false;

        launcher.Loadout.Consume(type);

        var fwd = Vec3.FromHeading(launcher.Heading);
        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = launcher.Pos,
            Vel = fwd * (type.Speed + launcher.Speed) + new Vec3(0, 0, launcher.ClimbRate),
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} launches {type.Name} at {target.Callsign}");
        return true;
    }

    /// <summary>
    /// Launch a SAM from a ground site at a target, if in envelope and ammo remains. The fire
    /// gate and the initial aim use the fire-control radar's *estimated* position (the contact),
    /// not the target's true state — the honest-sensing rule (mirrors <see cref="TryLaunchMissile"/>).
    /// </summary>
    public bool TryLaunchSam(Ground.SamSite site, Contact targetContact)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is not { Alive: true } || target.Faction == site.Faction) return false;
        if (!site.Alive) return false;
        if (site.Missiles <= 0) return false;

        var type = site.Missile;
        // Fire gate + initial aim on the radar estimate (honest), not the true position/altitude.
        var est = targetContact.EstimatedPosition;
        var dist = (est - site.Position).Length;
        if (dist > type.LaunchRange || dist < 200) return false;
        if (est.Z < 50 || est.Z > 25_000) return false;

        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = site.Id,
            LauncherIsGround = true,
            Faction = site.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = site.Position + new Vec3(0, 0, 10),
            Vel = (est - site.Position).Normalized * type.Speed,
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{site.Name} launches {type.Name} at {target.Callsign}");
        return true;
    }

    /// <summary>Display name of a missile's launcher (aircraft callsign or ground unit name).</summary>
    public string LauncherName(Missile m) =>
        m.LauncherIsGround
            ? _sim.GetGroundUnit(m.LauncherId)?.Name ?? "ground"
            : _sim.GetAircraft(m.LauncherId)?.Callsign ?? "?";

    /// <summary>
    /// The launcher's current radar contact on the missile's target, for midcourse
    /// guidance — or null if the missile can no longer be guided: it is not radar-guided
    /// (IR is fire-and-forget), its target was lost, the launcher is dead, or the
    /// launcher's radar no longer holds a contact on the target (out of range, jammed, or
    /// terrain-masked). The contact is an *estimate* (honest sensing): the missile steers
    /// on the launcher's picture, never on truth.
    /// </summary>
    private Contact? MidcourseContact(Missile m)
    {
        if (!m.Type.IsRadarGuided || m.TargetId is not { } targetId) return null;
        if (m.LauncherIsGround)
        {
            var site = _sim.GetGroundUnit(m.LauncherId);
            if (site is SamSite { Alive: true } s)
                return s.Contacts.FirstOrDefault(c => c.TargetId == targetId);
            return null;
        }
        var launcher = _sim.GetAircraft(m.LauncherId);
        if (launcher is not { Alive: true }) return null;
        return launcher.Contacts.FirstOrDefault(c => c.TargetId == targetId);
    }

    /// <summary>
    /// Gun attack: if the target is in range and aspect, fire real projectile rounds
    /// (each a <see cref="Bullet"/> dynamic object) at the weapon's fire rate. Skill
    /// shapes the aim error; a round only scores if its flight path actually reaches the
    /// target — a true projectile model, not instant hit. Returns whether any rounds were
    /// actually fired this call (so the pilot can announce the start of a gun attack).
    /// </summary>
    public bool FireGuns(Aircraft shooter, Contact targetContact, double dt)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is not { Alive: true }) return false;
        if (!shooter.Alive || shooter.Loadout.GunAmmo <= 0) return false;
        if (shooter.Faction == target.Faction) return false; // no friendly fire

        const double maxRange = 1_500;
        const double maxAspect = 0.55; // ~31°

        // Envelope on the sensor estimate (honest), not the true position/aspect.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - shooter.Pos).Length;
        if (dist > maxRange || dist < 50) return false;
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - shooter.Pos) - shooter.Heading));
        if (aspect > maxAspect) return false;

        var accuracy = shooter.Skill * (1.0 - aspect / maxAspect) * (1.0 - 0.4 * dist / maxRange);

        // 1200 rpm = 20 rounds/s, accumulated so fractional rounds carry over.
        var acc = (_gunAccum.TryGetValue(shooter.Id, out var a) ? a : 0.0) + 20.0 * dt;
        var rounds = (int)acc;
        _gunAccum[shooter.Id] = acc - rounds;
        rounds = Math.Min(rounds, shooter.Loadout.GunAmmo);
        if (rounds <= 0) return false;

        shooter.Loadout.GunAmmo -= rounds;
        for (var i = 0; i < rounds; i++)
            SpawnBullet(shooter, target, targetContact, accuracy);
        return true;
    }

    private void SpawnBullet(Aircraft shooter, Aircraft target, Contact targetContact, double accuracy)
    {
        const double bulletSpeed = 1_000; // m/s (30 mm cannon round)
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - shooter.Pos).Length;
        var tGo = dist / bulletSpeed;

        // Lead the (estimated) target to where it will be when the round arrives.
        var aim = estPos + targetContact.EstimatedVelocity * tGo;

        // Aim error: worse with distance and low skill.
        var err = (1.0 - accuracy) * dist * 0.15;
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
            Damage = 0.02,
        });
    }

    /// <summary>Advance all live gun rounds: fly, expire, and resolve hits (swept).</summary>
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
            if (b.Pos.Z <= _sim.Area.Terrain.HeightAt(b.Pos.X, b.Pos.Y) ||
                b.Pos.X < 0 || b.Pos.X > _sim.Area.Width || b.Pos.Y < 0 || b.Pos.Y > _sim.Area.Depth)
            {
                b.Alive = false;
                continue;
            }

            if (b.Age > b.Lifetime)
            {
                b.Alive = false;
                continue;
            }

            var target = b.TargetId.HasValue ? _sim.GetAircraft(b.TargetId.Value) : null;
            if (target is not { Alive: true }) continue;

            // Swept proximity: the round's path segment this tick vs the target.
            if (PointToSegment(target.Pos, prev, b.Pos) < 20)
            {
                b.Alive = false;
                var source = _sim.GetAircraft(b.LauncherId)?.Callsign ?? "?";
                ApplyDamage(target, b.Damage, source);
            }
        }

        _sim.Bullets.RemoveAll(b => !b.Alive);
    }

    /// <summary>Distance from point <paramref name="p"/> to the segment a→b.</summary>
    private static double PointToSegment(Vec3 p, Vec3 a, Vec3 b)
    {
        var ab = b - a;
        var t = MathUtil.Clamp(Vec3.Dot(p - a, ab) / Math.Max(1e-9, Vec3.Dot(ab, ab)), 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>Advance all live missiles and resolve hits, decoys and expiries.</summary>
    public void StepMissiles(double dt)
    {
        foreach (var m in _sim.Missiles)
        {
            if (m.State == MissileState.Dead) continue;
            m.Age += dt;

            var target = m.TargetId.HasValue ? _sim.GetAircraft(m.TargetId.Value) : null;
            var targetAlive = target is { Alive: true };

            if (m.State == MissileState.Coast)
            {
                m.CoastTime -= dt;
                if (m.CoastTime <= 0) m.State = MissileState.Seek;
            }
            else if (m.Decoyed)
            {
                // Decoyed: coasting straight (no guidance). After the type's
                // ReacquireDelay the decoy has burned out; a seeker that can
                // re-acquire (ReacquireDelay > 0) re-locks the true target if it is
                // still alive and within seeker range. A type with ReacquireDelay == 0
                // cannot re-acquire and stays decoyed (coasts off) — matching the older
                // and semi-active seekers that lock onto the decoy and are lost.
                if (m.Type.ReacquireDelay > 0 && m.Age - m.DecoyAge >= m.Type.ReacquireDelay)
                {
                    var orig = m.OriginalTargetId.HasValue ? _sim.GetAircraft(m.OriginalTargetId.Value) : null;
                    if (orig is { Alive: true } && (orig.Pos - m.Pos).Length <= m.Type.SeekerRange)
                    {
                        m.Decoyed = false;
                        m.TargetId = orig.Id;
                        m.SeekerTrack = null; // re-acquire from a fresh track, not the stale one
                        _sim.RaiseEvent(SimEventType.Info, $"{m.Type.Name} re-acquires its target");
                    }
                }
            }
            else if (targetAlive)
            {
                // Seeker guidance: the seeker can only track the target while it is within
                // its acquisition range. Inside that range it folds a noisy measurement
                // into its own track and steers on the estimate — honest, so sensor error
                // propagates through the whole shot. Beyond it the missile coasts straight
                // on its last velocity; it cannot re-converge on the target's true state.
                var dist = (target!.Pos - m.Pos).Length;
                if (dist <= m.Type.SeekerRange)
                {
                    // The seeker's position error: a small base (the data's SeekerError, a few
                    // metres — a real seeker is a precision instrument) plus a slow range term
                    // (0.2 m per km). The range term is deliberately gentle so the error stays
                    // *below* the proximity-fuse radius (18–30 m) across the whole seeker
                    // range: the adaptive CA filter then tracks a maneuvering target tightly
                    // and the missile actually gets inside the fuse. The dominant failure
                    // factors are the missile's turn-rate limit and the target's evasion, not
                    // seeker noise — matching how real shots are lost.
                    var err = m.Type.SeekerError + dist * 0.0002;
                    if (m.SeekerTrack == null) m.SeekerTrack = new KalmanTrack(err);
                    else if (m.Age - m.SeekerTrack.LastTime > StaleTrackGap)
                        // The target was out of range for a while; the track's last fix is
                        // stale and predicting over the gap would cause a wild steer on
                        // re-acquisition. Re-acquire from scratch (L15).
                        m.SeekerTrack = new KalmanTrack(err);
                    // The seeker's position error scales with range; keep the filter's
                    // measurement noise current so its gain tracks the true sensor quality.
                    m.SeekerTrack.MeasSigma = err;
                    var measurement = target!.Pos + new Vec3(
                        (_sim.Rng.NextDouble() * 2 - 1) * err,
                        (_sim.Rng.NextDouble() * 2 - 1) * err,
                        (_sim.Rng.NextDouble() * 2 - 1) * err * 0.5);
                    // The seeker's time base is the missile's own age, not the global battle
                    // clock: the filter only ever uses the *delta* between fixes, and the age
                    // advances in StepMissiles whether the sim is driven by Tick or stepped
                    // directly, so the velocity estimate stays well-defined in both (P3).
                    m.SeekerTrack.Update(measurement, m.Age);
                    Steer(m, m.SeekerTrack.Position, m.SeekerTrack.Velocity, m.SeekerTrack.Acceleration, dt);
                }
                else
                {
                    // Midcourse guidance: a radar-guided missile is steered by the
                    // launcher's radar via datalink until its own seeker activates. The
                    // launcher's contact is an *estimate* (honest sensing — the missile
                    // never sees the target's true state), so the midcourse updates carry
                    // the same sensor error as the launcher's radar. If the launcher dies
                    // or loses the contact (out of range, jammed, or terrain-masked), the
                    // missile falls back to inertial coasting until the seeker activates.
                    var contact = MidcourseContact(m);
                    if (contact is not null)
                        Steer(m, contact.EstimatedPosition, contact.EstimatedVelocity, Vec3.Zero, dt);
                    // else: no midcourse updates — coast straight (Vel unchanged).
                }
            }

            var prev = m.Pos;
            m.Pos = m.Pos + m.Vel * dt;
            // The range budget is consumed at the *design* speed (L14): right after an
            // air launch the missile's real speed is higher (it inherits the launcher's
            // velocity) until Steer snaps it back, but the energy budget burns at the
            // design rate, so the flight lasts the MaxRange/Speed the data implies
            // instead of ending early.
            m.Travelled += m.Type.Speed * dt;

            // X13: a missile that strikes the ground is destroyed (it can't fly through a
            // mountain). Aircraft get this terrain check in the flight model; projectiles
            // previously ignored it and flew through terrain until their fuel ran out.
            if (m.Pos.Z <= _sim.Area.Terrain.HeightAt(m.Pos.X, m.Pos.Y))
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} hit the ground");
                continue;
            }

            // X13: a missile that leaves the battle area is out of the battle — destroy it
            // rather than letting it fly outside the map until its fuel runs out.
            if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} left the battle area");
                continue;
            }

            if (m.Travelled > m.Type.MaxRange)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} expired");
                continue;
            }

            if (!targetAlive) continue; // coast until fuel runs out

            // Swept proximity fuse: test the missile's path segment this tick against the
            // target's *swept path* (its start→end segment this tick), so a fast missile
            // (a SAM moves ~140 m per 0.1 s tick against a 30 m fuse) cannot tunnel
            // through the target between ticks, and a missile crossing the target's path
            // (not just its endpoint) still scores (L16). The four endpoint-to-segment
            // distances approximate the segment-segment distance well at these lengths.
            var fuseDist = Math.Min(
                Math.Min(
                    PointToSegment(target!.PrevPos, prev, m.Pos),
                    PointToSegment(target!.Pos, prev, m.Pos)),
                Math.Min(
                    PointToSegment(prev, target!.PrevPos, target!.Pos),
                    PointToSegment(m.Pos, target!.PrevPos, target!.Pos)));
            if (fuseDist < m.Type.Proximity)
            {
                m.State = MissileState.Dead;
                var pk = m.Type.Pk * EvasionFactor(target, m) * _sim.Weather.MissileFactor;
                if (_sim.Rng.NextDouble() < pk)
                {
                    ApplyDamage(target, 0.5 + _sim.Rng.NextDouble() * 0.4, LauncherName(m));
                    _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} hit {target.Callsign}");
                }
                else
                {
                    _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} missed {target.Callsign}");
                }
            }
        }

        _sim.Missiles.RemoveAll(m => m.State == MissileState.Dead);
    }

    private void ApplyDamage(Aircraft target, double amount, string sourceName)
    {
        if (!target.Alive) return;
        target.Integrity -= amount;
        if (target.Integrity <= 0)
        {
            FlightModel.Destroy(target, sourceName);
            _sim.RaiseEvent(SimEventType.Kill, $"{target.Callsign} destroyed by {sourceName}");
        }
    }

    /// <summary>
    /// Proportional-navigation-ish guidance: steer the missile's velocity toward a lead
    /// point computed from the guidance estimate (<paramref name="estPos"/> +
    /// <paramref name="estVel"/> + <paramref name="estAcc"/>), not the target's true state.
    /// This is what makes the honest launch aim actually cause misses — the missile steers on
    /// its own (noisy) estimate. The lead point uses the full constant-acceleration
    /// prediction, so it accounts for the target's turn over the time-to-go (the CA model's
    /// whole purpose, P3). Shared by the terminal seeker (the Kalman track) and midcourse
    /// guidance (the launcher's radar contact, which has no acceleration estimate).
    /// </summary>
    private static void Steer(Missile m, Vec3 estPos, Vec3 estVel, Vec3 estAcc, double dt)
    {
        var toTarget = estPos - m.Pos;
        var dist = Math.Max(1.0, toTarget.Length);
        var tGo = dist / Math.Max(1.0, m.Speed);
        var predicted = estPos + estVel * tGo + estAcc * (tGo * tGo * 0.5);

        var current = m.Vel.Normalized;
        var wanted = (predicted - m.Pos).Normalized;
        var cosA = MathUtil.Clamp(Vec3.Dot(current, wanted), -1, 1);
        var angle = Math.Acos(cosA);
        if (angle < 1e-6)
        {
            m.Vel = wanted * m.Type.Speed;
            m.LoadFactor = 1.0; // flying straight
            return;
        }

        var t = Math.Min(1.0, m.Type.TurnRate * dt / angle);
        var sinA = Math.Sin(angle);
        m.Vel = (current * (Math.Sin((1 - t) * angle) / sinA) + wanted * (Math.Sin(t * angle) / sinA)) * m.Type.Speed;

        // The guidance load factor: how hard the missile is turning, in g.
        // (Guarded: the turn rate is a per-second quantity, undefined at dt = 0.)
        if (dt > 0)
            m.LoadFactor = (t * angle / dt) * m.Speed / FlightModel.G;
    }

    /// <summary>Hard-evading targets are harder to hit with IR missiles.</summary>
    private static double EvasionFactor(Aircraft target, Missile m)
    {
        if (m.Type.IsRadarGuided) return 1.0;
        var evading = target.LoadFactor > 3.5 || Math.Abs(target.Bank) > 0.9;
        if (!evading) return 1.0;
        return Math.Max(0.3, 1.0 - 0.5 * Math.Min(1.0, m.Age / 3.0));
    }
}

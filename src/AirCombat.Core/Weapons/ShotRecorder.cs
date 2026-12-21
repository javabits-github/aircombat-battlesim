using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The validation harness's data source (J1): the shot records (T3.5) and the lock-loss
/// diagnostic (R9). Nothing here is consumed by the simulation logic and nothing touches
/// the RNG, so the records cannot affect the deterministic outcome. Extracted from
/// <see cref="WeaponsSystem"/>.
/// </summary>
internal sealed class ShotRecorder
{
    private readonly WeaponsSystem _weapons;
    private readonly BattleSimulation _sim;

    internal ShotRecorder(WeaponsSystem weapons)
    {
        _weapons = weapons;
        _sim = weapons.Sim;
    }

    /// <summary>
    /// Records a diagnostic <see cref="LockLoss"/> for a missile whose midcourse datalink
    /// picture was just lost (it is going pitbull). Captures the cause factors (range,
    /// stealth, jamming, who else was holding the target, and how stale the last estimate
    /// was) for post-battle analysis. Reads state only - it never touches the RNG or mutates
    /// any simulation state, so it cannot affect the deterministic outcome.
    /// </summary>
    internal void RecordLockLoss(Missile m, Aircraft target)
    {
        var launcherName = _weapons.LauncherName(m);
        var launcherAlive = m.LauncherIsGround
            ? _sim.GetGroundUnit(m.LauncherId) is { Alive: true }
            : _sim.GetAircraft(m.LauncherId) is { Alive: true };

        // The launcher's own radar range (weather-adjusted): the airframe's radar for an air
        // launch, the SamSite's fire-control radar for a ground launch.
        double radarRange;
        Vec3 launcherPos;
        if (m.LauncherIsGround)
        {
            var site = _sim.GetGroundUnit(m.LauncherId);
            launcherPos = site?.Pos ?? Vec3.Zero;
            radarRange = site is SamSite s ? s.RadarRange * _sim.WeatherAt(launcherPos).SensorFactor : 0;
        }
        else
        {
            var air = _sim.GetAircraft(m.LauncherId);
            launcherPos = air?.Pos ?? Vec3.Zero;
            radarRange = (air?.Model.RadarRange ?? 0) * _sim.WeatherAt(launcherPos).SensorFactor;
        }

        // The RCS the launcher's radar sees: aspect-dependent (T2.3) - the angle between
        // the target's nose and the line from the target to the launcher.
        var aspect = MathUtil.WrapAngle(Vec3.HeadingOf(launcherPos - target.Pos) - target.Heading);
        var rcs = target.Model.RcsAt(aspect);
        var stealthFactor = Math.Pow(rcs, 0.25);
        var distToLauncher = (target.Pos - launcherPos).Length;
        var ew = _sim.GetEwSuite(target.Id);
        var jammed = ew != null && ew.Jamming && distToLauncher < target.Model.JammerRange;
        // T3.2(a): the launcher's effective range against a jamming target is the
        // burn-through radius (the return must beat the noise + jamming floor).
        var effectiveRadarRange = radarRange * stealthFactor;
        if (jammed)
            effectiveRadarRange = JammingPhysics.BurnThroughRange(effectiveRadarRange, target.Model.JammerPower, JammingPhysics.AirSensitivity);

        // Who else (allied air sensors) still holds the target? The datalink shares the
        // faction picture, so the lock is lost only when no allied sensor holds it either.
        var alliedHolding = 0;
        var nearestAllyDist = double.MaxValue;
        foreach (var a in _sim.Aircraft)
        {
            if (!a.Alive || a.Faction != m.Faction || a.Id == m.LauncherId) continue;
            var dist = (target.Pos - a.Pos).Length;
            if (dist < nearestAllyDist) nearestAllyDist = dist;
            foreach (var c in a.OwnContacts)
                if (c.TargetId == target.Id) { alliedHolding++; break; }
        }

        var hasDataLink = !m.LauncherIsGround && _sim.GetAircraft(m.LauncherId) is { } l && l.Model.HasDataLink;

        _sim.LockLosses.Add(new LockLoss(
            Time: _sim.Time,
            MissileId: m.Id,
            MissileName: m.Name,
            LauncherId: m.LauncherId,
            LauncherName: launcherName,
            TargetId: target.Id,
            TargetName: target.Callsign,
            DistToLauncher: distToLauncher,
            LauncherRadarRange: radarRange,
            TargetRcs: rcs,
            EffectiveRadarRange: effectiveRadarRange,
            Jammed: jammed,
            LauncherAlive: launcherAlive,
            HasDataLink: hasDataLink,
            AlliedHolding: alliedHolding,
            NearestAllyDist: nearestAllyDist,
            EstimateAge: m.Age - m.LastEstTime,
            EstimateError: (target.Pos - m.LastEstPos).Length,
            MissileDistToTarget: (target.Pos - m.Pos).Length,
            MissileAge: m.Age,
            MissileState: m.State.ToString()));
    }

    // --- T3.5: shot records (the validation harness's data source) -----------------
    // The records are never consumed by the simulation logic and never touch the RNG,
    // so they cannot affect the deterministic battle outcome (the LockLoss contract).

    /// <summary>
    /// Record a missile shot's terminal resolution. The target is resolved through the
    /// unified lookup (aircraft or ground unit); a decoy nulls the live target, so the
    /// original launch target is reported when it is gone. The closest approach is the
    /// closest distance the missile achieved to the target over its whole flight: the
    /// minimum of the swept fuze gate distance passed by the fuze site (<paramref
    /// name="closestApproach"/>, the segment-vs-segment distance the Pk roll was tested
    /// against — more accurate than a per-tick point sample) and the point-sampled
    /// whole-flight minimum (<see cref="Missile.MinDistToTarget"/>, tracked every tick the
    /// target was alive). A flyout failure passes no gate distance, so it falls back to
    /// the whole-flight minimum — never to the distance at resolution, which for a terrain
    /// impact / expiry far from the target is not "closest". <paramref name="pkAtFuze"/>
    /// is F0's instrumentation hook: the terminal Pk the fuze roll was tested against,
    /// passed by the fuze site for the fuze outcomes (Hit / Kill / Miss) - the exact
    /// value the roll consumed, so the record cannot drift from the physics. Null for the
    /// outcomes that never fuze. <paramref name="damage"/> is the structural damage
    /// (Integrity delta) the hit removed, measured by the caller around the lethality
    /// call - null when the shot damaged nothing (or for a bomb blast that hurt nobody).
    /// </summary>
    internal void RecordShot(Missile m, ShotOutcome outcome, double? closestApproach, double? pkAtFuze = null, double? damage = null)
    {
        var targetId = m.TargetId ?? m.OriginalTargetId;
        var target = targetId is { } id ? MissileTargets.ById(_sim, id) : null;
        // The true closest approach over the flight: prefer the tighter of the swept gate
        // distance (fuze outcomes) and the whole-flight point-sampled minimum. The gate
        // can be closer than the per-tick sample (a fast missile crosses the fuse between
        // ticks) and the flight minimum can be closer than the gate tick (the missile may
        // have been closest on an earlier pass). When neither is known, fall back to the
        // resolution-time distance to a live target - the last honest measurement.
        double? closest = closestApproach;
        if (m.MinDistToTarget is { } min)
            closest = closest is { } c ? Math.Min(c, min) : min;
        closest ??= target is { Alive: true } t2 ? (t2.Pos - m.Pos).Length : null;

        _sim.ShotRecords.Add(new Shot(
            Time: _sim.Time,
            WeaponName: m.Type.Name,
            LauncherId: m.LauncherId,
            LauncherFaction: m.Faction,
            TargetId: targetId,
            TargetFaction: target is { } t ? t.Faction : null,
            Outcome: outcome,
            Decoyed: m.Decoyed,
            GatePredictedHit: m.GatePredictedHit,
            ClosestApproach: closest,
            LaunchTargetId: m.LaunchTargetId,
            Endgame: CaptureEndgame(m, target, outcome, pkAtFuze),
            LaunchRange: m.LaunchRange > 0 ? m.LaunchRange : null,
            Damage: damage));
    }

    /// <summary>
    /// F0: build the endgame instrumentation for one missile resolution - or null for a
    /// bomb, which bypasses the seeker machinery and carries no endgame model (C5). Reads
    /// state only: the closest-approach tracker (<see cref="Missile.MinDistToTarget"/>),
    /// the target's peak G since launch, and the endgame geometry (aspect, closing speed,
    /// LOS rate) from the <b>true</b> state at resolution - the seeker flies on its own
    /// noisy estimate, so the estimate can differ (documented on <see cref="Endgame"/>).
    /// The geometry is computed against whatever target resolves at resolution (a dead
    /// target's final position is still the geometry the missile died relative to); a null
    /// field is "not measurable" (no target, or the fuze never fired for the Pk).
    /// </summary>
    private Endgame? CaptureEndgame(Missile m, IEntity? target, ShotOutcome outcome, double? pkAtFuze)
    {
        if (m.Type.IsBomb) return null; // no seeker, no endgame model (C5)

        double? aspect = null, closingSpeed = null, losRate = null;
        if (target is { } te)
        {
            // The endgame geometry, the same decomposition the PN law flies (GuidanceLaw):
            // the LOS vector missile -> target, the relative velocity, and the LOS-relative
            // drift. Taken from the true state, not the seeker's estimate.
            var los = te.Pos - m.Pos;
            var dist = los.Length;
            if (dist > 1e-6)
            {
                var rHat = los / dist;
                var vRel = te.Velocity - m.Vel;
                var radial = Vec3.Dot(vRel, rHat);
                closingSpeed = -radial; // positive when closing
                losRate = (vRel - rHat * radial).Length / dist;
                // Aspect: the angle between the target's nose and the direction to the
                // missile - 0 = the missile is in the target's nose (head-on), π = tail-chase
                // (the IR rear-hemisphere boost's geometry, T2.2).
                aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(m.Pos - te.Pos) - te.Heading));
            }
        }

        return new Endgame(
            MinDistance: m.MinDistToTarget,
            TargetPeakG: m.TargetG,
            Aspect: aspect,
            ClosingSpeed: closingSpeed,
            LosRate: losRate,
            PkAtFuze: outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss ? pkAtFuze : null,
            WentPitbull: m.PitbullActive);
    }

    /// <summary>Record a gun round's terminal resolution (see <see cref="RecordShot(Missile, ShotOutcome, double?, double?, double?)"/>).</summary>
    internal void RecordShot(Bullet b, ShotOutcome outcome, double? closestApproach)
    {
        var target = b.TargetId.HasValue ? _sim.GetAircraft(b.TargetId.Value) : null;
        _sim.ShotRecords.Add(new Shot(
            Time: _sim.Time,
            WeaponName: "gun",
            LauncherId: b.LauncherId,
            LauncherFaction: b.Faction,
            TargetId: b.TargetId,
            TargetFaction: target?.Faction,
            Outcome: outcome,
            Decoyed: false,
            GatePredictedHit: false, // guns are the fallback weapon: they have no no-escape gate
            ClosestApproach: closestApproach ?? (target is { Alive: true } t ? (t.Pos - b.Pos).Length : null)));
    }

}

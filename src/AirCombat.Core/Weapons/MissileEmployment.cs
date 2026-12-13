using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Missile employment (J1): the honest fire gate for air and ground launches (T2.1b's
/// energy-model envelope, T4.3(b)'s IR lock, T4.3(c)'s damage check, W2.1b's
/// fire-and-forget quality exemption) and the shared post-gate construction that makes a
/// gate-accepted shot and a scripted one fly the identical profile. Extracted from
/// <see cref="WeaponsSystem"/>.
/// </summary>
internal sealed class MissileEmployment
{
    private readonly BattleSimulation _sim;

    internal MissileEmployment(WeaponsSystem weapons) => _sim = weapons.Sim;

    /// <summary>
    /// Launch a missile if the target is in envelope and the weapon is available. The
    /// fire gate uses the sensor <paramref name="targetContact"/> (estimated position /
    /// aspect) so the decision and the gate agree and neither reads the true state.
    /// </summary>
    public bool TryLaunchMissile(Aircraft launcher, Contact targetContact, MissileType type, double launchPct = 1.0)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is null) return false;
        if (!target.Alive || target.Faction == launcher.Faction) return false;
        if (!launcher.Alive) return false;
        if (launcher.Loadout.Count(type) <= 0) return false;
        // T4.3(c): a jet hit by a missile that survives takes its launch/arming systems
        // with it — below half integrity the missiles cannot be fired at all (the gun
        // still does, at a degraded rate: Aircraft.EffectiveGunRate). The pilot's
        // InEnvelope carries the same check (the decision/gate agreement rule).
        if (!launcher.MissilesServiceable) return false;
        // I1 (subsystem damage): radar kill — no shots. A radar-guided missile is the
        // launcher's fire-control product: SARH rides the launcher's illumination, ARH
        // is cued by the radar fix, and the midcourse update needs the radar alive. A
        // dark radar (Radar subsystem lost) refuses every radar-guided type; the IR
        // seeker and the gun are passive/unguided and unaffected. The pilot's InEnvelope
        // carries the same check (the decision/gate agreement rule, as above).
        if (type.IsRadarGuided && !launcher.RadarServiceable) return false;

        // Fire gate on the sensor estimate (honest), not the true position/aspect.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - launcher.Pos).Length;
        if (dist < 100) return false; // too close to launch
        // Cheap hard-cap pre-check: the usable range is ≤ LaunchRange, so a contact beyond
        // it fails the gate regardless of the no-escape range — skip the (expensive) energy
        // integration for it. This keeps the per-tick cost down at scale (the gate runs for
        // every missile × contact every tick).
        if (dist > type.LaunchRange) return false;
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - launcher.Pos) - launcher.Heading));
        if (aspect > type.MaxAspect) return false;
        // T4.3(b): IR launch doctrine — the seeker must see the target's hot side. The IR
        // signature aspect (the angle between the target's estimated heading and the bearing
        // from the estimated target to the launcher) scales the seeker's lock range: a tail
        // chase sees the exhaust plume (full lock range), a head-on aspect sees the cold nose
        // (0.4×). A shot beyond the aspect-scaled lock range is not taken — the seeker could
        // not acquire it at launch, so firing would spend the missile on a lock that never
        // forms. Honest: the estimated position + velocity, like every other gate term. This
        // is the same signature geometry the fuze's rear-hemisphere Pk boost rewards, read at
        // the launch end — the gate and the Pk agree on which aspects are good IR shots, so
        // the gate's selectivity respects the boost instead of firing IR at any range/aspect.
        if (!type.IsRadarGuided)
        {
            var tv = targetContact.EstimatedVelocity;
            // No heading estimate (a stationary target) → the expected signature over an
            // unknown aspect: the mean of the linear front→rear ramp is the side anchor.
            var sigAspect = tv.Length < 1.0 ? Math.PI / 2
                : IrPhysics.SignatureAspect(launcher.Pos, estPos, Vec3.HeadingOf(tv));
            var irLock = IrPhysics.SeekerLockRange(type.LockRange, sigAspect,
                _sim.WeatherAt(launcher.Pos).MissileFactor);
            if (dist > irLock) return false;
        }
        // T4.3(b): the minimum launch range (warhead arming + seeker acquisition distance).
        // 0 = absent; the 100 m physical floor above already applies to every missile.
        if (dist < type.MinLaunchRange) return false;
        // Track-quality gate (defense in depth with the pilot's InEnvelope): a coasted
        // (predicted) or low-quality track is not launch-worthy — firing on a stale or
        // jammed track wastes the missile. Shot discipline scales with skill (T3.1c):
        // a poor pilot fires on a marginal track, a top-skill pilot holds fire until it
        // is good. W2.1b: the fire-and-forget exemption mirrors the pilot's — an ARH
        // (Fox 3) homes on its own seeker, so a fresh jamming-degraded radar fix cues
        // it; a SARH keeps the full bar. Same predicate, same flag: decision and gate
        // agree (the T4.3(c) rule).
        if (!targetContact.IsLaunchWorthy(Contact.MinQualityForSkill(launcher.Skill), type.IsFireAndForget)) return false;
        // T2.1(b): the launch envelope from the energy model (launch altitude/speed + target
        // altitude + the target's radial velocity), not the scalar LaunchRange. The no-escape
        // range (the range within which the missile can close on a fleeing target) is the
        // binding constraint; the design LaunchRange is kept as a hard cap. The missile
        // inherits the launcher's velocity, so a faster launch has more energy and a longer
        // envelope; a higher target altitude (the missile must climb) shortens it. The pilot's
        // launch aggressiveness (launchPct) scales the usable range so the gate agrees with
        // the pilot's InEnvelope decision (a conservative pilot waits until the target is
        // closer than the full envelope before firing).
        var targetVel = targetContact.EstimatedVelocity;
        // T4.1a: the missile's initial state. An energy-model missile inherits the
        // launcher's airspeed along its nose plus the climb rate (its motor then boosts it
        // to the design max); a legacy constant-speed missile has no motor, so the
        // constant-speed abstraction flies at its design max. The gate uses the identical
        // initial state as the live missile (BuildAndLaunch), so the gate and the fly-out
        // agree (T4.1b: the two-body no-escape model integrates from it).
        var inheritedSpeed = MissileKinematics.HasEnergyModel(type) ? launcher.Speed : type.Speed;
        var launchVel = Vec3.FromHeading(launcher.Heading) * inheritedSpeed + new Vec3(0, 0, launcher.ClimbRate);
        var rne = MissileKinematics.NoEscapeRange(type, launcher.Pos, launchVel, estPos, targetVel, MissileKinematics.EvadeReactionTime, _sim.WeatherAt(launcher.Pos));
        var maxLaunch = Math.Min(type.LaunchRange, Math.Max(0.0, rne)) * launchPct;
        if (dist > maxLaunch) return false;

        launcher.Loadout.Consume(type);
        // T2.1c (threshold re-tuned in T4.1a): a shot beyond a quarter of the missile's max
        // range from a loft-capable type (LoftAngle > 0) lofts — it climbs during boost to
        // trade speed for altitude, then dives down on the target. The high-altitude coast is
        // in thinner air (less drag), so a lofted shot out-ranges a direct one; real BVR
        // missiles loft well inside their max range (the 150 km AIM-120D lofts on a 40 km
        // shot), so the threshold is a quarter of max range, not half. A short shot or a
        // no-loft type flies direct. Honest: the decision uses the sensor-estimated range
        // (dist), not the true one — so the gate passes it to the shared construction.
        // The gate path builds directly (no re-checks): its own checks above are the whole
        // decision, so a gate-accepted shot always launches, exactly as before T4.1d.
        // gatePredicted: true — the no-escape gate predicted this shot would reach the
        // target (T4.1c: the flag rides the missile to its Shot record for the
        // gate/flyout agreement diagnostic).
        return BuildAndLaunch(launcher, target, type,
            lofting: type.LoftAngle > 0 && dist > 0.25 * type.MaxRange,
            gatePredicted: true);
    }

    /// <summary>
    /// Launch a missile without the fire gate (T4.1d): the scripted must-hit canary's forced
    /// shot. The construction is the gate's own post-check path (see
    /// <see cref="BuildAndLaunch"/>) minus the gate and minus the loadout spend: the shot
    /// is scripted, not drawn from the rack. The <paramref name="lofting"/> override is the
    /// honest-sensing seam: the gate passes its sensor-estimated-range decision; a caller
    /// with no contact (the canary) omits it and the true range decides. The physical
    /// floor (100 m) still applies: closer than that, no missile can be launched safely.
    /// </summary>
    public bool LaunchMissile(Aircraft launcher, Aircraft target, MissileType type, bool? lofting = null)
    {
        if (launcher is not { Alive: true } || target is not { Alive: true }) return false;
        if (launcher.Faction == target.Faction) return false;
        if ((target.Pos - launcher.Pos).Length < 100) return false; // the physical floor: too close to launch
        // gatePredicted: false — the shot bypasses the no-escape gate (the canary tests
        // the flyout, not the gate), so it is excluded from the agreement diagnostic.
        return BuildAndLaunch(launcher, target, type, lofting, gatePredicted: false);
    }

    /// <summary>
    /// The shared post-gate construction (T4.1d): the gate path (<see cref="TryLaunchMissile"/>)
    /// and the no-gate path (<see cref="LaunchMissile"/>) both build the missile here, so a
    /// gate-accepted shot and a scripted shot fly the identical profile from the identical
    /// initial state. No checks: the caller has decided the shot is legal.
    /// <paramref name="gatePredicted"/> (T4.1c) records on the missile whether the shot
    /// passed the no-escape fire gate, for the gate/flyout agreement diagnostic.
    /// </summary>
    private bool BuildAndLaunch(Aircraft launcher, Aircraft target, MissileType type, bool? lofting = null, bool gatePredicted = false)
    {
        var dist = (target.Pos - launcher.Pos).Length;
        lofting ??= type.LoftAngle > 0 && dist > 0.25 * type.MaxRange;
        var fwd = Vec3.FromHeading(launcher.Heading);
        var inheritedSpeed = MissileKinematics.HasEnergyModel(type) ? launcher.Speed : type.Speed;
        var vel = fwd * inheritedSpeed + new Vec3(0, 0, launcher.ClimbRate);
        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            LaunchTargetId = target.Id,
            Pos = launcher.Pos,
            Vel = vel,
            LaunchSpeed = vel.Length,
            Lofting = lofting.Value,
            GatePredictedHit = gatePredicted,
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
            LaunchTargetId = target.Id,
            Pos = site.Position + new Vec3(0, 0, 10),
            Vel = (est - site.Position).Normalized * type.Speed,
            LaunchSpeed = type.Speed, // ground-launched: the ground adds no inherited velocity
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{site.Name} launches {type.Name} at {target.Callsign}");
        return true;
    }


}


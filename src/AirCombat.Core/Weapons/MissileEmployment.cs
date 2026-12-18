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
        // F1: observer-only gate telemetry - every refusal below names the gate that refused it.
        var gate = _sim.LaunchGate;
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is null) { gate.Record(LaunchGateRejection.TargetUnavailable); return false; }
        if (!target.Alive) { gate.Record(LaunchGateRejection.TargetUnavailable); return false; }
        // I3: with the IFF model on, the squadron's rules of engagement decide whether this shot
        // is permitted, on the identification the launcher's own picture carries (honest - no truth
        // read of the target). With it off (the default - every existing battle) the bare faction
        // gate stands, byte-for-byte the pre-I3 check.
        if (_sim.IffEnabled)
        {
            if (!_sim.RoePermits(launcher, targetContact)) { gate.Record(LaunchGateRejection.RoeRefused); return false; }
        }
        else if (target.Faction == launcher.Faction)
        {
            gate.Record(LaunchGateRejection.FriendlyForce);
            return false;
        }
        if (!launcher.Alive) { gate.Record(LaunchGateRejection.LauncherDead); return false; }
        if (launcher.Loadout.Count(type) <= 0) { gate.Record(LaunchGateRejection.NotCarried); return false; }
        // T4.3(c): a jet hit by a missile that survives takes its launch/arming systems
        // with it - below half integrity the missiles cannot be fired at all (the gun
        // still does, at a degraded rate: Aircraft.EffectiveGunRate). The pilot's
        // InEnvelope carries the same check (the decision/gate agreement rule).
        if (!launcher.MissilesServiceable) { gate.Record(LaunchGateRejection.SystemsDead); return false; }
        // I1 (subsystem damage): radar kill - no shots. A radar-guided missile is the
        // launcher's fire-control product: SARH rides the launcher's illumination, ARH
        // is cued by the radar fix, and the midcourse update needs the radar alive. A
        // dark radar (Radar subsystem lost) refuses every radar-guided type; the IR
        // seeker and the gun are passive/unguided and unaffected. The pilot's InEnvelope
        // carries the same check (the decision/gate agreement rule, as above).
        if (type.IsRadarGuided && !launcher.RadarServiceable) { gate.Record(LaunchGateRejection.RadarDead); return false; }

        // Fire gate on the sensor estimate (honest), not the true position/aspect.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - launcher.Pos).Length;
        if (dist < 100) { gate.Record(LaunchGateRejection.TooClose); return false; } // too close to launch
        // Cheap hard-cap pre-check: the usable range is <= LaunchRange, so a contact beyond
        // it fails the gate regardless of the no-escape range - skip the (expensive) energy
        // integration for it. This keeps the per-tick cost down at scale (the gate runs for
        // every missile x contact every tick).
        if (dist > type.LaunchRange) { gate.Record(LaunchGateRejection.LaunchRangeCap); return false; }
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - launcher.Pos) - launcher.Heading));
        if (aspect > type.MaxAspect) { gate.Record(LaunchGateRejection.Aspect); return false; }
        // T4.3(b): IR launch doctrine - the seeker must see the target's hot side. The IR
        // signature aspect (the angle between the target's estimated heading and the bearing
        // from the estimated target to the launcher) scales the seeker's lock range: a tail
        // chase sees the exhaust plume (full lock range), a head-on aspect sees the cold nose
        // (0.4x). A shot beyond the aspect-scaled lock range is not taken - the seeker could
        // not acquire it at launch, so firing would spend the missile on a lock that never
        // forms. Honest: the estimated position + velocity, like every other gate term. This
        // is the same signature geometry the fuze's rear-hemisphere Pk boost rewards, read at
        // the launch end - the gate and the Pk agree on which aspects are good IR shots, so
        // the gate's selectivity respects the boost instead of firing IR at any range/aspect.
        if (!type.IsRadarGuided)
        {
            var tv = targetContact.EstimatedVelocity;
            // No heading estimate (a stationary target) -> the expected signature over an
            // unknown aspect: the mean of the linear front->rear ramp is the side anchor.
            var sigAspect = tv.Length < 1.0 ? Math.PI / 2
                : IrPhysics.SignatureAspect(launcher.Pos, estPos, Vec3.HeadingOf(tv));
            var irLock = IrPhysics.SeekerLockRange(type.LockRange, sigAspect,
                _sim.WeatherAt(launcher.Pos).MissileFactor);
            if (dist > irLock) { gate.Record(LaunchGateRejection.IrLockRange); return false; }
        }
        // T4.3(b): the minimum launch range (warhead arming + seeker acquisition distance).
        // 0 = absent; the 100 m physical floor above already applies to every missile.
        if (dist < type.MinLaunchRange) { gate.Record(LaunchGateRejection.MinLaunchRange); return false; }
        // Track-quality gate (defense in depth with the pilot's InEnvelope): a coasted
        // (predicted) or low-quality track is not launch-worthy - firing on a stale or
        // jammed track wastes the missile. Shot discipline scales with skill (T3.1c):
        // a poor pilot fires on a marginal track, a top-skill pilot holds fire until it
        // is good. W2.1b: the fire-and-forget exemption mirrors the pilot's - an ARH
        // (Fox 3) homes on its own seeker, so a fresh jamming-degraded radar fix cues
        // it; a SARH keeps the full bar. Same predicate, same flag: decision and gate
        // agree (the T4.3(c) rule).
        if (!targetContact.IsLaunchWorthy(Contact.MinQualityForSkill(launcher.Skill), type.IsFireAndForget)) { gate.Record(LaunchGateRejection.TrackQuality); return false; }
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
        if (dist > maxLaunch) { gate.Record(LaunchGateRejection.NoEscape); return false; }

        launcher.Loadout.Consume(type);
        // T2.1c (threshold re-tuned in T4.1a): a shot beyond a quarter of the missile's max
        // range from a loft-capable type (LoftAngle > 0) lofts - it climbs during boost to
        // trade speed for altitude, then dives down on the target. The high-altitude coast is
        // in thinner air (less drag), so a lofted shot out-ranges a direct one; real BVR
        // missiles loft well inside their max range (the 150 km AIM-120D lofts on a 40 km
        // shot), so the threshold is a quarter of max range, not half. A short shot or a
        // no-loft type flies direct. Honest: the decision uses the sensor-estimated range
        // (dist), not the true one - so the gate passes it to the shared construction.
        // The gate path builds directly (no re-checks): its own checks above are the whole
        // decision, so a gate-accepted shot always launches, exactly as before T4.1d.
        // gatePredicted: true - the no-escape gate predicted this shot would reach the
        // target (T4.1c: the flag rides the missile to its Shot record for the
        // gate/flyout agreement diagnostic).
        var launched = BuildAndLaunch(launcher, target, type,
            lofting: type.LoftAngle > 0 && dist > 0.25 * type.MaxRange,
            gatePredicted: true);
        // I3: a shot released at a contact that is not a confirmed hostile is logged as an ROE
        // violation - permitted under a weapons-free ROE, but worth auditing (the acceptance
        // trail). Only when the IFF model is on; off, every contact is an enemy.
        if (launched && _sim.IffEnabled && targetContact.Identification != Identification.Hostile)
            _sim.RaiseEvent(SimEventType.RoeViolation,
                $"{launcher.Callsign} fired {type.Name} at {target.Callsign} — not a confirmed hostile");
        return launched;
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
        // gatePredicted: false - the shot bypasses the no-escape gate (the canary tests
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
            LaunchRange = dist, // the true launcher-to-target range at launch (the gate's decision used the sensor estimate; the record carries the fact)
            Lofting = lofting.Value,
            GatePredictedHit = gatePredicted,
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} launches {type.Name} at {target.Callsign}");
        return true;
    }

    /// <summary>
    /// Launch an anti-ship missile at a ship (I2): the strike path's fire gate. The
    /// target is a <b>ship</b> (not an aircraft), so the air-to-air gate's terms (the
    /// target's g, the IR aspect signature, the data-link engagement hold) do not apply;
    /// what carries over is the honest-sensing rule (the gate fires on the sensor
    /// <paramref name="targetContact"/>'s estimate), the loadout spend, the serviceable
    /// check, and the launch-envelope geometry (the no-escape range from the energy
    /// model, the hard launch-range cap). The anti-ship specifics:
    /// <list type="bullet">
    /// <item>The sea-skimmer floor (<see cref="Tuning.Naval.SeaSkimLaunchFloor"/>): a
    /// shot taken from below the floor's altitude-over-target is refused - the missile's
    /// dive to a sea-skimming target needs the geometry (the strike discipline's floor).</item>
    /// <item>The target must be an enemy ship, afloat.</item>
    /// <item>The gate is <i>fire-and-forget</i>-shaped: an AShM's seeker homes on the
    /// ship's surface return autonomously (the same exemption an ARH gets), so a fresh
    /// (non-coasted) radar fix cues it even below the quality bar.</item>
    /// </list>
    /// The construction is the shared <see cref="BuildAndLaunchShip"/> - the gate and the
    /// fly-out agree by construction, like every other launch path.
    /// </summary>
    public bool TryLaunchAntiShip(Aircraft launcher, Ship target, Contact targetContact, MissileType type, double launchPct = 1.0)
    {
        if (target is not { Alive: true } || target.Faction == launcher.Faction) return false;
        if (!launcher.Alive) return false;
        if (!type.IsAntiShip) return false; // the gate is the anti-ship path's - an A2A missile is not it
        if (launcher.Loadout.Count(type) <= 0) return false;
        // T4.3(c): a wounded jet's launch systems are dead (the same check the air gate carries).
        if (!launcher.MissilesServiceable) return false;
        // I1: a radar kill - no radar-guided shots. An AShM is radar-guided fire control:
        // a dark radar refuses it (the pilot's side action carries the same check).
        if (type.IsRadarGuided && !launcher.RadarServiceable) return false;

        // Fire gate on the sensor estimate (honest), not the true position.
        var estPos = targetContact.EstimatedPosition;
        var dist = (estPos - launcher.Pos).Length;
        if (dist < 100) return false; // too close to launch (the universal floor)
        if (dist > type.LaunchRange) return false; // the hard cap pre-check
        var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(estPos - launcher.Pos) - launcher.Heading));
        if (aspect > type.MaxAspect) return false;
        // T4.3(b): the minimum launch range (warhead arming + seeker acquisition).
        if (dist < type.MinLaunchRange) return false;
        // The sea-skimmer floor (I2): the launch altitude over the target must clear the
        // dive geometry the seeker's sea-skim profile demands.
        if (launcher.Pos.Z - estPos.Z < Tuning.Naval.SeaSkimLaunchFloor) return false;
        // Track-quality gate (the fire-and-forget shape): a coasted track is never
        // launch-worthy; a fresh radar fix cues the autonomous seeker (the ARH exemption).
        if (!targetContact.IsLaunchWorthy(Contact.MinQualityForSkill(launcher.Skill), type.IsFireAndForget)) return false;

        // The launch envelope from the energy model (the same two-body no-escape model
        // the air gate uses - the missile flies the same profile), with the design
        // launch range as the hard cap and the pilot's aggressiveness scaling it.
        // I2: the AShM's launch velocity is <b>target-directed</b> (the ARM/SAM
        // convention - the missile is cued at the contact, not inherited along the
        // launcher's nose): its own seeker homes on the ship's surface return
        // autonomously, so the midcourse only needs a heading toward the estimated
        // target. The gate and the construction (<see cref="BuildAndLaunchShip"/>)
        // both derive the velocity from the same sensor estimate - they agree by
        // construction, like every other launch path.
        var targetVel = targetContact.EstimatedVelocity;
        var launchVel = (estPos - launcher.Pos).Normalized * type.Speed;
        var rne = MissileKinematics.NoEscapeRange(type, launcher.Pos, launchVel, estPos, targetVel, MissileKinematics.EvadeReactionTime, _sim.WeatherAt(launcher.Pos));
        var maxLaunch = Math.Min(type.LaunchRange, Math.Max(0.0, rne)) * launchPct;
        if (dist > maxLaunch) return false;

        launcher.Loadout.Consume(type);
        return BuildAndLaunchShip(launcher, target, targetContact, type, gatePredicted: true);
    }

    /// <summary>
    /// The shared anti-ship construction (I2): the gate path builds the missile here -
    /// the same initial state the no-escape gate predicted from: a <b>target-directed</b>
    /// launch velocity at the design speed (the ARM/SAM convention - the contact cue is
    /// the ship's estimated position, the seeker homes autonomously, and the ground-
    /// launched SAM path uses the identical convention), so the gate and the fly-out
    /// agree by construction. <paramref name="gatePredicted"/> records on the missile
    /// whether the shot passed the fire gate (the gate/flyout agreement diagnostic, as
    /// every launch path carries).
    /// </summary>
    private bool BuildAndLaunchShip(Aircraft launcher, Ship target, Contact targetContact, MissileType type, bool gatePredicted)
    {
        var est = targetContact.EstimatedPosition;
        var vel = (est - launcher.Pos).Normalized * type.Speed;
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
            LaunchRange = (target.Pos - launcher.Pos).Length, // the true launcher-to-target range at launch (the gate used the sensor estimate)
            Lofting = false, // a sea-skim profile: the AShM dives to the waterline, it does not loft
            GatePredictedHit = gatePredicted,
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} launches {type.Name} at {target.Name}");
        return true;
    }

    /// <summary>
    /// Launch a SAM from a ground site at a target, if in envelope and ammo remains. The fire
    /// gate and the initial aim use the fire-control radar's *estimated* position (the contact),
    /// not the target's true state - the honest-sensing rule (mirrors <see cref="TryLaunchMissile"/>).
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
            LaunchRange = (target.Pos - site.Position).Length, // the true site-to-target range at launch (the gate used the radar estimate)
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{site.Name} launches {type.Name} at {target.Callsign}");
        return true;
    }

    /// <summary>
    /// Launch an area-defence SAM from a ship at a target (I2): the ship's own fire
    /// control - the same construction as the ground site's (the honest fire gate on the
    /// radar estimate, the ammo spend, the reaction cooldown is the ship's), with the
    /// ship's position as the launch point. The ship's area defence is an <i>area</i>
    /// weapon against aircraft, not a point-defence interception of inbound missiles
    /// (documented: the SAM model has no inbound-interception role).
    /// </summary>
    public bool TryLaunchSamFromShip(Ship ship, Contact targetContact)
    {
        var target = _sim.GetAircraft(targetContact.TargetId);
        if (target is not { Alive: true } || target.Faction == ship.Faction) return false;
        if (!ship.Alive || ship.Sam is not { } type) return false;
        if (ship.Missiles <= 0) return false;

        // Fire gate + initial aim on the radar estimate (honest), not the true state.
        var est = targetContact.EstimatedPosition;
        var dist = (est - ship.Pos).Length;
        if (dist > type.LaunchRange || dist < 200) return false;
        if (est.Z < 50 || est.Z > 25_000) return false;

        var m = new Missile(_sim.NextId())
        {
            Type = type,
            LauncherId = ship.Id,
            LauncherIsGround = true, // the ship is a surface launcher: no inherited velocity, ground-path guidance
            Faction = ship.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            LaunchTargetId = target.Id,
            Pos = ship.Pos + new Vec3(0, 0, 10),
            Vel = (est - ship.Pos).Normalized * type.Speed,
            LaunchSpeed = type.Speed,
            LaunchRange = (target.Pos - ship.Pos).Length, // the true ship-to-target range at launch (the gate used the radar estimate)
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{ship.Name} launches {type.Name} at {target.Callsign}");
        return true;
    }


}


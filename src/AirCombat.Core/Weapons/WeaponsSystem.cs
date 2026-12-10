using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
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

    /// <summary>
    /// The illumination gimbal limit (rad) of an aircraft radar guiding a semi-active
    /// missile (T4.1b). A SARH missile homes on the *reflection* of its launcher's radar
    /// energy, so the launcher must keep its radar transmitting with the target inside the
    /// antenna's gimbal — ±60° is the representative fighter set. A launcher that turns
    /// cold, beams, or loses its own radar picture loses the shot; a fire-and-forget ARH
    /// (the AIM-120D) does not pay this cost. Without it, a SARH shooter that cranks or
    /// evades keeps guiding a missile it is no longer illuminating, erasing the active
    /// radar's core advantage.
    /// </summary>
    private const double IlluminationGimbal = 1.05; // ~60°

    /// <summary>Create the weapons system for a battle.</summary>
    public WeaponsSystem(BattleSimulation sim) => _sim = sim;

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

    /// <summary>
    /// Launch an ARM (air-launched anti-radiation missile, T3.2(c)) at a ground emitter, if
    /// the launcher carries one and the emitter is within the ARM's launch envelope. The fire
    /// gate and the initial aim use the RWR's <i>estimated</i> emitter position (honest
    /// sensing) — the pilot never reads the emitter's true state. The ARM is fire-and-forget:
    /// its seeker homes on the emitter's own radiation (and re-selects the best emitter each
    /// tick), so there is no midcourse guidance and no no-escape-range gate — the seeker, not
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
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} launches {type.Name} at {emitter.Name}");
        return true;
    }

    /// <summary>
    /// Release a bomb (C5) at an enemy ground target, if the launcher carries one. The
    /// bomb is unguided: it inherits the release aircraft's velocity and falls
    /// ballistically (see <see cref="StepBomb"/>), detonating on impact over the ground
    /// units within its blast radius. The target id is bookkeeping only (the shot record's
    /// intended target) — the bomb does not home on it. The release decision — whether the
    /// ballistic solution actually lands on the target — is the pilot's (the CCIP-style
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
            // no motor of its own — the type declares no speed).
            Vel = launcher.Velocity,
            LaunchSpeed = launcher.Speed,
        };
        _sim.Missiles.Add(m);
        _sim.RaiseEvent(SimEventType.Launch, $"{launcher.Callsign} releases {type.Name} at {target.Name}");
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
    /// terrain-masked). A semi-active (SARH) shot is stricter still: it needs the
    /// launcher's own radar transmitting with the target inside the antenna gimbal (T4.1b),
    /// because it homes on the *reflection* of that illumination. The contact is an
    /// *estimate* (honest sensing): the missile steers on the launcher's picture, never on
    /// truth.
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
        // A semi-active (SARH) missile is guided by the launcher's *own* radar
        // illumination, not by the faction's data-linked picture: the radar must be
        // transmitting and the target must be inside the antenna's gimbal limit. A
        // launcher that turns cold, beams, or hands the target to a wingman loses the
        // shot — the cost of SARH that a fire-and-forget ARH never pays (T4.1b). An
        // active (ARH) missile keeps the launcher's contact list, which includes the
        // data link: a networked picture can still feed its midcourse updates.
        if (m.Type.IsSemiActive)
        {
            if (!launcher.RadarOn) return null;
            // The illumination must be a *radar* return, not a passive (visual/IR/IRST)
            // track: a semi-active missile homes on the reflection of the radar, so a
            // launcher with the radar on but only a passive track on the target cannot
            // guide it. (A coasted radar track still counts — the missile homes on the
            // stale estimate until the radar re-acquires, the same tolerance the midcourse
            // picture has.)
            var own = launcher.OwnContacts.FirstOrDefault(c => c.TargetId == targetId && c.Source == SensorType.Radar);
            if (own is null) return null;
            var bearing = Math.Abs(MathUtil.WrapAngle(
                Vec3.HeadingOf(own.EstimatedPosition - launcher.Pos) - launcher.Heading));
            return bearing <= IlluminationGimbal ? own : null;
        }
        return launcher.Contacts.FirstOrDefault(c => c.TargetId == targetId);
    }

    /// <summary>
    /// Records a diagnostic <see cref="LockLoss"/> for a missile whose midcourse datalink
    /// picture was just lost (it is going pitbull). Captures the cause factors (range,
    /// stealth, jamming, who else was holding the target, and how stale the last estimate
    /// was) for post-battle analysis. Reads state only — it never touches the RNG or mutates
    /// any simulation state, so it cannot affect the deterministic outcome.
    /// </summary>
    private void RecordLockLoss(Missile m, Aircraft target)
    {
        var launcherName = LauncherName(m);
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

        // The RCS the launcher's radar sees: aspect-dependent (T2.3) — the angle between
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
    /// given distance (the fuse gate) or, for the other outcomes, the distance to a live
    /// target (null when there is none).
    /// </summary>
    private void RecordShot(Missile m, ShotOutcome outcome, double? closestApproach)
    {
        var targetId = m.TargetId ?? m.OriginalTargetId;
        var target = targetId is { } id ? GetMissileTargetById(id) : null;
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
            ClosestApproach: closestApproach ?? (target is { Alive: true } t2 ? (t2.Pos - m.Pos).Length : null),
            LaunchTargetId: m.LaunchTargetId));
    }

    /// <summary>Record a gun round's terminal resolution (see <see cref="RecordShot(Missile, ShotOutcome, double?)"/>).</summary>
    private void RecordShot(Bullet b, ShotOutcome outcome, double? closestApproach)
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

        // The gun's cyclic rate (rounds/s): the airframe's spec (T4.2b), or the generic
        // gun's 20, scaled by damage (T4.3c: EffectiveGunRate — a jammed gun mount fires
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

        // Aim error (W5): the sight cone — worse with distance and low skill, its
        // coefficient the gun's own (T4.2b: muzzle velocity and mounting shape it) —
        // plus the lead error: the aim point is tGo seconds ahead, and the target's
        // maneuvering during that flight displaces the impact point ~½·a·tGo², so the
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
                RecordShot(b, ShotOutcome.TerrainImpact, null);
                continue;
            }
            if (b.Pos.X < 0 || b.Pos.X > _sim.Area.Width || b.Pos.Y < 0 || b.Pos.Y > _sim.Area.Depth)
            {
                b.Alive = false;
                RecordShot(b, ShotOutcome.LeftArea, null);
                continue;
            }

            if (b.Age > b.Lifetime)
            {
                b.Alive = false;
                RecordShot(b, ShotOutcome.Expired, null);
                continue;
            }

            var target = b.TargetId.HasValue ? _sim.GetAircraft(b.TargetId.Value) : null;
            if (target is not { Alive: true }) continue;

            // Swept proximity: the round's path segment this tick vs the target.
            var dist = PointToSegment(target.Pos, prev, b.Pos);
            if (dist < GunPhysics.SweepRadius)
            {
                b.Alive = false;
                var source = _sim.GetAircraft(b.LauncherId)?.Callsign ?? "?";
                // C2: marginal-hit damage — the round's damage scales with how close its
                // path actually came: full inside the lethal radius, tapering linearly to
                // zero at the sweep edge (the old model dealt the full round damage for
                // every path within the sweep — the documented WWII gun-Pk lever).
                var damage = b.Damage * GunPhysics.MarginalHitFactor(dist);
                // The target was alive (checked above), so if it is not after the damage
                // the round delivered the killing blow.
                ApplyDamage(target, damage, source);
                RecordShot(b, target.Alive ? ShotOutcome.Hit : ShotOutcome.Kill, dist);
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

            // The load factor is the guidance turn command: it is only defined for the tick
            // that runs a steer. Reset it to the straight-flight value (1 g — the same
            // convention Steer uses for a collision-course fly-out) so a tick that does
            // *not* steer — a decoy coast, a dead target, a midcourse coast, the post-burnout
            // Coast state — does not carry the previous turn's load into the drag model. A
            // missile that stops commanding a turn relaxes to straight flight; it does not
            // sustain the old load and keep paying the induced drag (K·cl²) for a turn it is
            // not making. Steer overwrites this whenever it steers, so a maneuvering missile
            // is unaffected. This also aligns the fly-out with the gate's Intercept, which
            // recomputes its load factor every step and never freezes one — without it a
            // missile decoyed mid-turn coasts while bleeding speed at its old turn's drag.
            m.LoadFactor = 1.0;

            // C5: a bomb is a gravity-delivered munition — no motor, no guidance, no
            // seeker, no proximity fuse. It falls ballistically (the trapezoidal update
            // in StepBomb is exact for constant gravity and matches the closed-form
            // release solution the pilot computes) and detonates on terrain impact — an
            // impact fuze spraying its blast over the ground units within the radius.
            // It bypasses the guidance/target/fuze machinery below entirely: a bomb
            // never steers, never decoys, and is never intercepted by the seeker logic.
            if (m.Type.IsBomb)
            {
                StepBomb(m, dt);
                continue;
            }

            // T3.2(c) ARM: a pure ARM (air-launched, anti-radiation) homes on the best
            // radiating emitter (a ground SAM site, or a radiating aircraft) — ground-first,
            // then nearest. It keeps its current target while that is still a live emitter of
            // the opposing faction; otherwise it re-selects (or goes dark and coasts if none
            // is in range). This runs before the target is resolved so the seeker sees the
            // (possibly new) target. A ground-launched anti-radiation missile (a SAM) does
            // not re-select — its target is fixed; it only gains the home-on-jam lock below.
            if (m.Type.IsAntiRadiation && !m.LauncherIsGround)
                UpdateArmTarget(m);

            // T3.2(c): the target resolves to an aircraft OR a ground unit (a SAM site). An
            // anti-radiation missile (an ARM) can home on a ground emitter; a normal
            // missile's target is always an aircraft, for which the ground lookup returns
            // null and the behaviour is unchanged.
            var target = GetMissileTarget(m);
            var targetAlive = target is { Alive: true };

            // T2.2(c): track the peak load factor the target has pulled since launch.
            // The terminal Pk is scaled by this (TerminalPk). A peak — not the
            // instantaneous g at the fuze — because a pilot's defensive burst (a 3–8 s
            // hard turn) usually ends before the intercept: at the moment the fuze fires
            // the target is often flying straight again, but it was a hard-maneuvering
            // defender during the engagement. The flight model rate-limits bank, so a
            // sub-second spike cannot inflate the peak; the 10 g cap is a safety margin
            // (no aircraft sustains more than its structural limit, ~7–9 g).
            if (targetAlive)
                m.TargetG = Math.Max(m.TargetG, Math.Min(10.0, target!.LoadFactor));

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
                    // T3.2(c): resolve through the unified lookup — an ARM that re-selected
                    // onto a ground emitter re-acquires it; the aircraft-only lookup of
                    // before would have failed for a ground target.
                    var orig = m.OriginalTargetId is { } oid ? GetMissileTargetById(oid) : null;
                    if (orig is { Alive: true })
                    {
                        // Q4: the seeker re-locks the original target if its *predicted*
                        // position (the last track coasted forward on its velocity, or the
                        // true position if it holds no track) is within seeker range — not the
                        // true distance. A real re-acquiring seeker searches from where it
                        // last had the target; the coast is a tight estimate, so the gate
                        // barely moves. (The Alive check stays: a dead, grounded target is not
                        // a valid lock, which a real seeker's target validation rejects.)
                        var estPos = m.SeekerTrack is { HasFix: true } t
                            ? t.Position + t.Velocity * (m.Age - t.LastTime)
                            : orig.Pos;
                        if ((estPos - m.Pos).Length <= m.Type.SeekerRange)
                        {
                            m.Decoyed = false;
                            m.TargetId = orig.Id;
                            m.SeekerTrack = null; // re-acquire from a fresh track, not the stale one
                            _sim.RaiseEvent(SimEventType.Info, $"{m.Type.Name} re-acquires its target");
                        }
                    }
                }
            }
            else if (targetAlive)
            {
                // Seeker guidance: the seeker can only track the target while it is within
                // its acquisition range. Inside that range it folds a noisy measurement
                // into its own track and steers on the estimate — honest, so sensor error
                // propagates through the whole shot. Beyond it the missile is on midcourse
                // guidance; if the datalink picture is lost it goes pitbull (inertial
                // flight to the last intercept solution) until the seeker activates; with
                // neither it coasts straight on its last velocity.
                // Q4: the seeker gates on its own *estimate* of the target's range, not the
                // true distance. While it is actively tracking (a fresh track) it uses the
                // track's position — a tight CA estimate a few metres from truth, so the gate
                // barely moves. When the track is stale or absent (the seeker has been in
                // midcourse, or this is the first tick) it falls back to the true distance to
                // (re-)acquire — a single bootstrap read, like the IR sensor's first tick.
                var trackFresh = m.SeekerTrack is { HasFix: true } t && m.Age - t.LastTime <= StaleTrackGap;
                var seekerPos = trackFresh ? m.SeekerTrack!.Position : target!.Pos;
                var dist = (seekerPos - m.Pos).Length;
                // The launcher's radar picture on the target (null if the launcher can no
                // longer see it — out of range/aspect, jammed past burn-through, or dead).
                var contact = MidcourseContact(m);
                // A semi-active seeker is a passive receiver: it can only track while the
                // launcher's radar keeps illuminating the target. An active (ARH) or IR seeker
                // homes autonomously within its own range, independent of the launcher. So a
                // semi-active missile's seeker is "live" only while the launcher holds a
                // contact; the moment that illumination is lost the seeker is blind and the
                // missile falls through to midcourse/pitbull below. This is what makes a
                // fire-and-forget ARH (the F-16's AIM-120) outperform a SARH (the MiG-29's
                // R-27) against a maneuvering, jamming defender.
                var seekerLive = !m.Type.IsSemiActive || contact is not null;
                if (dist <= m.Type.SeekerRange && seekerLive)
                {
                    m.PitbullActive = false; // the seeker has taken over; leave pitbull
                    // The seeker's position error: a small base (the data's SeekerError, a few
                    // metres — a real seeker is a precision instrument) plus a slow range term
                    // (0.2 m per km). The range term is deliberately gentle so the error stays
                    // *below* the proximity-fuse radius (18–30 m) across the whole seeker
                    // range: the adaptive CA filter then tracks a maneuvering target tightly
                    // and the missile actually gets inside the fuse. The dominant failure
                    // factors are the missile's turn-rate limit and the target's evasion, not
                    // seeker noise — matching how real shots are lost.
                    var err = m.Type.SeekerError + dist * 0.0002;
                    // T3.2(c): a radiating emitter is a strong, bright signal — the seeker
                    // locks onto it tightly (a fixed, range-independent error) instead of the
                    // noisy RCS return that degrades with distance. For a ground-launched
                    // missile this is home-on-jam (the target's jammer beacons it); for an
                    // ARM it is the clean lock on the emitter it is homing on.
                    if (IsBeacon(m, target!))
                        err = m.Type.SeekerError * 0.5;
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
                    // T3.2(c): a fixed ground asset (SAM site, radar) does not maneuver, so the
                    // intercept solution is its current position — no velocity/acceleration lead.
                    // Leading a stationary target on the filter's vel/acc estimates (which wobble
                    // around zero and are amplified by the time-to-go) would aim the missile tens
                    // of metres off. Aircraft and mobile ground vehicles still get the full lead.
                    var stationary = target!.Kind == EntityKind.GroundStation;
                    var leadVel = stationary ? Vec3.Zero : m.SeekerTrack.Velocity;
                    var leadAcc = stationary ? Vec3.Zero : m.SeekerTrack.Acceleration;
                    Steer(m, m.SeekerTrack.Position, leadVel, leadAcc, dt);
                }
                else
                {
                    // Midcourse guidance: a radar-guided missile is steered by the
                    // launcher's radar via datalink until its own seeker activates. The
                    // launcher's contact (computed above) is an *estimate* (honest sensing —
                    // the missile never sees the target's true state), so the midcourse
                    // updates carry the same sensor error as the launcher's radar. A
                    // semi-active missile that lost the launcher's illumination reaches here
                    // with a null contact and goes pitbull (or coasts) — it cannot home on its
                    // own, unlike an active or IR seeker.
                    if (contact is not null)
                    {
                        // Datalink is live: steer on the contact and record it as the last
                        // guidance estimate (the pitbull's starting point if the link drops).
                        m.PitbullActive = false;
                        Steer(m, contact.EstimatedPosition, contact.EstimatedVelocity, Vec3.Zero, dt, record: true);
                    }
                    else if (m.Type.IsRadarGuided && m.HasEstimate)
                    {
                        // Pitbull: the datalink picture is gone (the target maneuvered out
                        // of range of every friendly sensor, or the launcher died). The
                        // missile flies to a *fixed* intercept point — the last guidance
                        // estimate extrapolated to the intercept, computed ONCE when the
                        // link dropped — instead of coasting straight on a stale velocity.
                        // A real missile keeps flying to where its target was last predicted
                        // to be after the datalink drops ("go pitbull").
                        //
                        // The point is fixed (not re-aimed every tick): a shot that was
                        // already on a clean closing path stays on it (the fixed point is
                        // where it was already aiming, so the steer is ~0 — no over-correction),
                        // while an off-course shot turns once toward the intercept solution.
                        if (!m.PitbullActive)
                        {
                            // Diagnostic: record why the datalink picture was lost. The record's
                            // RCS/jamming terms are defined for an aircraft target; a ground
                            // target (an ARM that re-selected onto an emitter) has no RCS
                            // return to report, so it is not recorded.
                            if (target is Aircraft lockTarget)
                                RecordLockLoss(m, lockTarget);
                            var dtSince = m.Age - m.LastEstTime;
                            var estPos = m.LastEstPos + m.LastEstVel * dtSince + m.LastEstAcc * (dtSince * dtSince * 0.5);
                            var tGo = Math.Max(1.0, (estPos - m.Pos).Length) / Math.Max(1.0, m.Speed);
                            m.PitbullPoint = estPos + m.LastEstVel * tGo + m.LastEstAcc * (tGo * tGo * 0.5);
                            m.PitbullActive = true;
                        }
                        // Steer toward the fixed point (zero target velocity/accel → fly
                        // straight to it; record: false keeps the last estimate untouched).
                        Steer(m, m.PitbullPoint, Vec3.Zero, Vec3.Zero, dt, record: false);
                    }
                    // else: no midcourse updates and no estimate yet — coast straight (Vel unchanged).
                }
            }

            // T2.1c: loft — a long shot climbs at LoftAngle through the whole burn (boost +
            // sustain) to trade speed for altitude, reaching a high apex, then dives down on
            // the target once the motor burns out. The high-altitude flight is in thinner air
            // (less drag), so a lofted long shot out-ranges a direct one. The climb preserves
            // the horizontal heading and the current speed (the energy is integrated by
            // StepSpeed below, which sees the climb via the gravity term); a decoyed missile
            // coasts straight (no loft).
            if (m.Lofting && !m.Decoyed && m.Type.LoftAngle > 0 && m.Age < m.Type.TotalBurnTime)
            {
                var v = Math.Max(1.0, m.Speed);
                var hLen = Math.Sqrt(m.Vel.X * m.Vel.X + m.Vel.Y * m.Vel.Y);
                var hDir = hLen > 1e-6
                    ? new Vec3(m.Vel.X / hLen, m.Vel.Y / hLen, 0)
                    : Vec3.FromHeading(0);
                m.Vel = (hDir * Math.Cos(m.Type.LoftAngle) + new Vec3(0, 0, Math.Sin(m.Type.LoftAngle))) * v;
            }

            // T2.1: integrate the energy (thrust − drag − gravity) after the guidance has
            // set the direction and load factor, so the drag sees the turn. A no-op for the
            // legacy constant-speed model. This runs before the position update so the
            // missile moves at its new speed this tick.
            MissileKinematics.StepSpeed(m, dt, _sim.WeatherAt(m.Pos));

            var prev = m.Pos;
            m.Pos = m.Pos + m.Vel * dt;
            // The range budget is consumed at the *actual* speed (T2.1): with the energy
            // model the missile's speed varies (it accelerates under thrust, decays under
            // drag and gravity), so the distance travelled is the real speed, not the
            // design value. The legacy constant-speed model still burns the budget at the
            // design rate (L14): right after an air launch the missile's real speed is
            // higher (it inherits the launcher's velocity) until Steer snaps it back, but
            // the energy budget burns at the design rate, so the flight lasts the
            // MaxRange/Speed the data implies instead of ending early.
            m.Travelled += (MissileKinematics.HasEnergyModel(m.Type) ? m.Speed : m.Type.Speed) * dt;

            // X13: a missile that strikes the ground is destroyed (it can't fly through a
            // mountain). Aircraft get this terrain check in the flight model; projectiles
            // previously ignored it and flew through terrain until their fuel ran out.
            if (m.Pos.Z <= _sim.Area.Terrain.HeightAt(m.Pos.X, m.Pos.Y))
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} hit the ground");
                RecordShot(m, ShotOutcome.TerrainImpact, null);
                continue;
            }

            // X13: a missile that leaves the battle area is out of the battle — destroy it
            // rather than letting it fly outside the map until its fuel runs out.
            if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} left the battle area");
                RecordShot(m, ShotOutcome.LeftArea, null);
                continue;
            }

            // T2.1: the end condition. With the energy model a missile is "out of energy"
            // when its propellant is exhausted and its speed has fallen below the floor —
            // the physical replacement for the range timer. The MaxRange is kept as a hard
            // cap (a missile can't fly further than its energy budget implies). The legacy
            // constant-speed model (IsExhausted is false) uses the range timer alone.
            var outOfEnergy = MissileKinematics.IsExhausted(m);
            if (outOfEnergy || m.Travelled > m.Type.MaxRange)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss,
                    $"{m.Type.Name} from {LauncherName(m)} {(outOfEnergy ? "ran out of energy" : "expired")}");
                RecordShot(m, outOfEnergy ? ShotOutcome.OutOfEnergy : ShotOutcome.Expired, null);
                continue;
            }

            if (!targetAlive) continue; // coast until fuel runs out

            // Swept proximity fuse. For an aircraft target, test the missile's path segment
            // this tick against the target's *swept path* (its start→end segment), so a fast
            // missile (a SAM moves ~140 m per 0.1 s tick against a 30 m fuse) cannot tunnel
            // through it between ticks, and a crossing still scores (L16). The four
            // endpoint-to-segment distances approximate the segment-segment distance well.
            // For a ground unit (a SAM site) — static or slowly mobile — a path-vs-point
            // check against its position suffices (T3.2(c): an ARM can hit a ground emitter).
            double fuseDist;
            if (target is Aircraft a)
            {
                fuseDist = Math.Min(
                    Math.Min(
                        PointToSegment(a.PrevPos, prev, m.Pos),
                        PointToSegment(a.Pos, prev, m.Pos)),
                    Math.Min(
                        PointToSegment(prev, a.PrevPos, a.Pos),
                        PointToSegment(m.Pos, a.PrevPos, a.Pos)));
            }
            else
            {
                fuseDist = PointToSegment(target!.Pos, prev, m.Pos);
            }

            if (fuseDist < m.Type.Proximity)
            {
                m.State = MissileState.Dead;
                var displayName = target is Aircraft ac ? ac.Callsign : target!.Name;
                var pk = target is Aircraft a2 ? TerminalPk(m, a2, fuseDist) : TerminalPkStatic(m, fuseDist);
                if (_sim.Rng.NextDouble() < pk)
                {
                    // W3(b): the consequence of a successful roll is the detonation
                    // distance — inside the warhead's lethal radius it is a kill, not a
                    // wound (see the ApplyMissileHit* helpers).
                    var killed = target is Aircraft a3
                        ? ApplyMissileHitOnAircraft(a3, fuseDist, m.Type, LauncherName(m))
                        : target is GroundUnit g3
                            ? ApplyMissileHitOnGround(g3, fuseDist, m.Type, LauncherName(m))
                            : false;
                    _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} hit {displayName}");
                    RecordShot(m, killed ? ShotOutcome.Kill : ShotOutcome.Hit, fuseDist);
                }
                else
                {
                    _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} missed {displayName}");
                    RecordShot(m, ShotOutcome.Miss, fuseDist);
                }
            }
        }

        _sim.Missiles.RemoveAll(m => m.State == MissileState.Dead);
    }

    // --- C5: bombs — gravity-delivered area weapons ---------------------------------

    /// <summary>
    /// Step a bomb in flight (C5): a pure ballistic fall under gravity — no thrust, no
    /// guidance, no drag (a documented simplification: the release solution the pilot
    /// computes predicts the same gravity-only parabola, so the gate and the fly-out
    /// agree exactly). The trapezoidal position update is exact for constant
    /// acceleration, so the flight matches the closed-form release prediction to the
    /// metre — the CCIP-style gate is tight and self-consistent by construction.
    ///
    /// <para>A bomb has two resolution events and nothing else: terrain impact (the
    /// impact fuze detonates it — <see cref="DetonateBomb"/>) or leaving the battle area
    /// (lost). There is no range expiry (the fall ends at the ground) and no proximity
    /// fuse (the impact fuze <i>is</i> the fuze).</para>
    /// </summary>
    private void StepBomb(Missile m, double dt)
    {
        // Exact for constant gravity: the position gets the half-step gravity term, the
        // velocity the full one (the trapezoidal form — the same parabola the release
        // solution solves in closed form).
        m.Pos = m.Pos + m.Vel * dt + new Vec3(0, 0, -0.5 * FlightModel.G * dt * dt);
        m.Vel = m.Vel + new Vec3(0, 0, -FlightModel.G * dt);

        // Impact fuze: striking the ground detonates the bomb (C5: the DEAD delivery —
        // area damage to the enemy ground units within the blast radius).
        if (m.Pos.Z <= _sim.Area.Terrain.HeightAt(m.Pos.X, m.Pos.Y))
        {
            DetonateBomb(m);
            return;
        }

        // X13 (as for missiles): a bomb that leaves the battle area is lost — no
        // detonation, just a spent release.
        if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
        {
            m.State = MissileState.Dead;
            _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} left the battle area");
            RecordShot(m, ShotOutcome.LeftArea, null);
        }
    }

    /// <summary>
    /// The bomb's impact-fuze detonation (C5): area damage. Every living enemy ground
    /// unit within the blast radius (<see cref="MissileType.EffectiveLethalRadius"/>)
    /// takes a terminal-Pk roll scaled by its distance from the impact — the same
    /// miss-distance lethality model as a direct hit (full effect at the impact point,
    /// half at the edge of the radius), so a cluster's wide pattern forgives a loose
    /// impact and a direct Mk-82 hit does not. Under the current ground-damage semantics
    /// (W3(b): a hit inside the lethal radius is a kill) a successful roll destroys the
    /// unit; the <c>damaged</c>/<c>killed</c> split keeps the record honest if the wound
    /// semantics ever diverge.
    ///
    /// <para>The shot records the best consequence across the blast: a kill if any unit
    /// was destroyed, a damaging hit if any roll landed without killing, and a miss
    /// otherwise — the bomb detonated where nothing could be hurt (the honest outcome of
    /// a release whose target drove out of the pattern, or a dud warhead).</para>
    /// </summary>
    private void DetonateBomb(Missile m)
    {
        m.State = MissileState.Dead;
        var impact = m.Pos;
        var radius = m.Type.EffectiveLethalRadius;
        var damaged = false;
        var killed = false;
        foreach (var e in _sim.AllEntities)
        {
            if (e is not GroundUnit g || !g.Alive || g.Faction == m.Faction) continue;
            var dist = (g.Pos - impact).Length;
            if (dist > radius) continue; // outside the blast — untouched
            var pk = TerminalPkStatic(m, dist);
            if (_sim.Rng.NextDouble() < pk)
            {
                damaged = true;
                if (ApplyMissileHitOnGround(g, dist, m.Type, LauncherName(m)))
                    killed = true;
            }
        }

        if (damaged)
            _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} detonated on impact");
        else
            _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} detonated on impact — nothing in the blast");
        // The closest-approach field carries the release's delivery error — the distance
        // from the impact point to the intended target (whatever its state: the blast may
        // have destroyed it) — for diagnosis.
        var intended = m.TargetId is { } tid ? _sim.GetGroundUnit(tid) : null;
        var deliveryError = intended is null ? (double?)null : (intended.Pos - impact).Length;
        RecordShot(m, killed ? ShotOutcome.Kill : damaged ? ShotOutcome.Hit : ShotOutcome.Miss, deliveryError);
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

    private void ApplyDamageToGround(GroundUnit target, double amount, string sourceName)
    {
        if (!target.Alive) return;
        target.Integrity -= amount;
        if (target.Integrity <= 0)
            DestroyGroundUnit(target, sourceName);
    }

    /// <summary>
    /// Destroy a ground unit: the emitter goes dark and the kill is raised. Shared by
    /// the attrition path (<see cref="ApplyDamageToGround"/>) and the warhead path
    /// (<see cref="ApplyMissileHitOnGround"/>).
    /// </summary>
    private void DestroyGroundUnit(GroundUnit target, string sourceName)
    {
        target.Alive = false;
        target.Integrity = 0.0;
        target.RadarState = RadarState.Off; // a destroyed emitter goes dark
        _sim.RaiseEvent(SimEventType.Kill, $"{target.Name} destroyed by {sourceName}");
    }

    /// <summary>
    /// W3(b): the consequence of a successful missile fuze roll against an aircraft. A
    /// warhead that detonates **inside its lethal radius** is a kill, not a wound: the
    /// fragmentation energy density at that range is catastrophic for an airframe (the
    /// geometry term in <see cref="TerminalPk"/> already treats the lethal radius as
    /// "the Pk halves here" — inside it, a successful roll destroys the target; the
    /// probability of the roll itself is unchanged). Outside the lethal radius the old
    /// wound semantics apply (0.5–0.9 integrity damage — a hit that survives wounds and
    /// degrades the jet per the T4.3(c) attrition model; a wounded target can still be
    /// finished off). Before W3(b) every successful roll was a wound, so a single
    /// missile hit could never kill a pristine jet — kills came only from second hits,
    /// which the external Pk anchors (and the physics) do not support.
    /// </summary>
    /// <returns>True if the target was destroyed by this hit.</returns>
    internal bool ApplyMissileHitOnAircraft(Aircraft target, double fuseDist, MissileType type, string sourceName)
    {
        if (!target.Alive) return false;
        if (fuseDist <= type.EffectiveLethalRadius)
        {
            FlightModel.Destroy(target, sourceName);
            _sim.RaiseEvent(SimEventType.Kill, $"{target.Callsign} destroyed by {sourceName}");
            return true;
        }
        ApplyDamage(target, 0.5 + _sim.Rng.NextDouble() * 0.4, sourceName);
        return !target.Alive;
    }

    /// <summary>
    /// W3(b): the missile fuze consequence against a ground unit — the same lethal-radius
    /// kill semantics as <see cref="ApplyMissileHitOnAircraft"/> (a SAM site hit inside
    /// the warhead's lethal radius is destroyed; outside it, the wound semantics apply).
    /// </summary>
    /// <returns>True if the unit was destroyed by this hit.</returns>
    internal bool ApplyMissileHitOnGround(GroundUnit target, double fuseDist, MissileType type, string sourceName)
    {
        if (!target.Alive) return false;
        if (fuseDist <= type.EffectiveLethalRadius)
        {
            DestroyGroundUnit(target, sourceName);
            return true;
        }
        ApplyDamageToGround(target, 0.5 + _sim.Rng.NextDouble() * 0.4, sourceName);
        return !target.Alive;
    }

    // --- T3.2(c): anti-radiation seeking (home-on-jam + ARM/SEAD) ---------------------
    // A missile's target id resolves to an aircraft OR a ground unit. A normal missile
    // always targets an aircraft (the ground lookup then returns null and every code path
    // behaves exactly as before); an anti-radiation missile (an ARM) can target a ground
    // emitter, which is what lets one kill a SAM site.

    /// <summary>
    /// Resolve a missile's target id to the entity it names: an aircraft, else a ground
    /// unit (a SAM site), else null (the id is stale — the target was destroyed and the
    /// id was never reused, or the missile has no target).
    /// </summary>
    private IEntity? GetMissileTarget(Missile m) =>
        m.TargetId is { } id ? GetMissileTargetById(id) : null;

    private IEntity? GetMissileTargetById(int id)
    {
        var aircraft = _sim.GetAircraft(id);
        return aircraft ?? (IEntity?)_sim.GetGroundUnit(id);
    }

    /// <summary>
    /// Whether an entity is currently a <b>radiating emitter</b> — transmitting
    /// electromagnetic energy a passive receiver can home on:
    /// <list type="bullet">
    /// <item>An <b>aircraft</b> radiates while its radar is on (emission control, T2.4b)
    /// or its jammer is transmitting (T3.2(b)).</item>
    /// <item>A <b>ground unit</b> with a radar (a SAM site's fire-control radar or an
    /// early-warning radar) radiates continuously while operational — ground radars do not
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
    /// <i>jammer</i>, while it transmits, is the beacon — <b>home-on-jam</b>. The target's
    /// own radar does not count: an aircraft with its radar on already presents a strong
    /// RCS return to the active seeker, so the anti-radiation channel adds value only
    /// against the much brighter jammer. (No range gate: within the SAM's engagement
    /// envelope the jammer signal is far above the passive channel's noise floor.)</item>
    /// <item>An <b>air-launched</b> ARM: any radiating emitter is a clean beacon — the
    /// seeker exists to home on emitters.</item>
    /// </list>
    /// A normal (non-anti-radiation) seeker never beacons.
    /// </summary>
    private bool IsBeacon(Missile m, IEntity target)
    {
        if (!m.Type.IsAntiRadiation) return false;
        if (m.LauncherIsGround)
            return target is Aircraft a && a.Model.JammerRange > 0
                && _sim.GetEwSuite(a.Id) is { Jamming: true };
        return IsRadiating(target);
    }

    /// <summary>
    /// ARM target selection (T3.2(c)): keep the current target while it is still a live
    /// opposing emitter; otherwise re-select the best radiating emitter in seeker range —
    /// SAM sites first (the priority SEAD targets), then other emitters (early-warning
    /// radars, radiating aircraft), nearest within a tier. With no emitter in range the
    /// missile goes dark (TargetId null) and coasts until one appears or its fuel runs
    /// out. Pure function of state (a fixed scan of <see cref="BattleSimulation.AllEntities"/>,
    /// whose snapshot order is stable) — no RNG, so determinism holds.
    /// </summary>
    private void UpdateArmTarget(Missile m)
    {
        var current = GetMissileTarget(m);
        if (current is { Alive: true } c && c.Faction != m.Faction && IsRadiating(c))
            return; // still a live opposing emitter — keep it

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

    /// <summary>
    /// Proportional-navigation guidance (T4.3(a)): steer the missile's velocity toward the
    /// PN command acceleration (<see cref="GuidanceLaw"/>: <c>N·V_c·λ̇</c> — the LOS rate
    /// taken directly from the guidance estimate's relative motion, scaled by the closing
    /// velocity), computed from the estimate (<paramref name="estPos"/> +
    /// <paramref name="estVel"/>), not the target's true state. This is what makes the
    /// honest launch aim actually cause misses — the missile steers on its own (noisy)
    /// estimate. The law nulls the line of sight (a collision-course fly-out) instead of
    /// extrapolating an intercept point over the time-to-go — the lead-point steer it
    /// replaced predicted the intercept with the CA model over the closing-scaled
    /// time-to-go (P3's turn compensation, the T4.1a fidelity fixes); PN gets the same
    /// turn compensation from the measured LOS rate, which is what makes a high-crossing
    /// shot's miss distance fall. The CA acceleration estimate (<paramref
    /// name="estAcc"/>) stays part of the seeker model — it is recorded for the pitbull's
    /// fixed-point extrapolation — but is no longer extrapolated into the steer. Shared by
    /// the terminal seeker (the Kalman track), midcourse guidance (the launcher's radar
    /// contact), and the pitbull (the fixed intercept point, with zero velocity /
    /// acceleration — PN flies it too: straight on when aligned, turning back onto it when
    /// off course). When <paramref name="record"/> is true (the default) the estimate is
    /// stored as the missile's last guidance estimate — the pitbull's starting point; the
    /// pitbull passes false so it does not overwrite it.
    ///
    /// <para>T2.1: the turn is capped by the <b>aerodynamic g limit</b> at the missile's
    /// current altitude (the air can only support so many g), and the speed is preserved —
    /// the energy is integrated by <see cref="MissileKinematics.StepSpeed"/>. For the legacy
    /// constant-speed model (a type without the energy fields) the turn is capped by the
    /// type's limit and the speed is reset to the design value with a small R6 bleed.</para>
    /// </summary>
    private void Steer(Missile m, Vec3 estPos, Vec3 estVel, Vec3 estAcc, double dt, bool record = true)
    {
        // Record the last guidance estimate so the missile can go pitbull (inertial flight
        // to the intercept point) when the datalink picture is lost. The pitbull branch
        // passes record: false so it does not overwrite the starting estimate.
        if (record)
        {
            m.LastEstPos = estPos;
            m.LastEstVel = estVel;
            m.LastEstAcc = estAcc;
            m.LastEstTime = m.Age;
            m.HasEstimate = true;
        }

        var toTarget = estPos - m.Pos;
        var dist = Math.Max(1.0, toTarget.Length);

        // T4.3(a): proportional navigation. The command is the PN acceleration —
        // N·V_c·λ̇, the LOS rate taken directly from the guidance estimate's relative
        // motion — not a lead point extrapolated over the time-to-go: the law nulls the
        // line of sight (a collision-course fly-out) instead of chasing a predicted
        // intercept. The seeker track supplies the relative motion (its position +
        // velocity); the CA acceleration estimate stays part of the seeker model (it is
        // recorded above for the pitbull's fixed-point extrapolation) but is no longer
        // extrapolated into the steer. The closing-speed clamp (floored — see GuidanceLaw)
        // lives in the law: a non-closing aspect gets a reduced residual command instead of
        // a reversed one, so an overshooting missile keeps a beam-turn authority and dies in
        // the engagement area instead of flying straight past.
        var aCmd = GuidanceLaw.PnAcceleration(m.Vel, toTarget, dist, estVel);

        var current = m.Vel.Normalized;
        // The direction the PN command pushes the velocity this tick. The turn is still
        // capped by the g limit below — the command can demand more authority than the
        // airframe has, so a hard-turning target still out-turns a low-g missile.
        var wanted = (m.Vel + aCmd * dt).Normalized;
        var cosA = MathUtil.Clamp(Vec3.Dot(current, wanted), -1, 1);
        var angle = Math.Acos(cosA);

        // T2.1: the energy model (boost/sustain/coast) vs the legacy constant-speed model.
        // The energy model has a physical speed (integrated by MissileKinematics.StepSpeed)
        // and an aero-g limit (the air can only support so many g at this altitude). The
        // legacy model has a constant design speed and no aero-g limit (the R6 bleed is
        // the only energy model).
        var hasEnergy = MissileKinematics.HasEnergyModel(m.Type);
        var maxG = hasEnergy
            ? Math.Min(m.Type.MaxTurnG, MissileKinematics.AeroG(m.Type, m.Speed, m.Pos.Z, m.Age, _sim.WeatherAt(m.Pos)))
            : m.Type.MaxTurnG;

        if (angle < 1e-6)
        {
            m.Vel = wanted * (hasEnergy ? m.Speed : m.Type.Speed);
            m.LoadFactor = 1.0; // flying straight
            return;
        }

        // Guidance authority is a load-factor limit, not an angular rate: a 40 g missile
        // at 850 m/s can turn ~0.46 rad/s (26°/s). The angle turned this tick is therefore
        // capped by ω_max·dt (a fast missile is less agile in degrees per second than a slow
        // one with the same airframe limit), which is what lets a hard-turning target
        // out-turn a low-g missile and beat it kinematically.
        var maxOmega = maxG * FlightModel.G / Math.Max(1.0, m.Speed);
        var t = Math.Min(1.0, maxOmega * dt / angle);
        var sinA = Math.Sin(angle);
        var direction = current * (Math.Sin((1 - t) * angle) / sinA) + wanted * (Math.Sin(t * angle) / sinA);

        // The guidance load factor: how hard the missile is turning, in g. Capped at the
        // type's limit (or the aero-g limit for the energy model) — when the whole
        // correction fits in one tick (t == 1) the raw angle/dt is a discretisation
        // artifact, not a sustained load.
        // (Guarded: the turn rate is a per-second quantity, undefined at dt = 0.)
        m.LoadFactor = dt > 0
            ? Math.Min(maxG, (t * angle / dt) * m.Speed / FlightModel.G)
            : 1.0;

        // The speed. T2.1: the energy model preserves the current speed — the energy is
        // integrated by MissileKinematics.StepSpeed (thrust − drag − gravity), which runs
        // after this in StepMissiles. The legacy constant-speed model resets to the design
        // speed each tick, with a small R6 bleed for the turn (a bounded stopgap for the
        // induced drag: a real rocket motor still has thrust, so the speed never collapses
        // to zero; a full-rate turn costs a few percent).
        var speed = hasEnergy
            ? m.Speed
            : m.Type.Speed / (1.0 + 0.0005 * Math.Max(0.0, m.LoadFactor - 1.0));
        m.Vel = direction * speed;
    }

    /// <summary>
    /// The terminal hit probability (T2.2): a function of the <b>miss distance</b>, the
    /// warhead's lethal radius, and the target's defensive effort — not a flat coin flip.
    /// The geometry term is <c>L²/(L² + d²)</c> (1.0 at a 0 m miss, 0.5 at one lethal
    /// radius, 0.2 at two) — monotonic in the miss distance — scaled by the type's base Pk
    /// (the max Pk at a 0 m miss, encoding warhead power × target fragility) and the
    /// weather. For IR, a rear-aspect (tail-chase) shot is a good kill and gets a boost.
    ///
    /// <para>T2.2(c): the target's defensive effort acts through its <b>peak load factor</b>
    /// since launch (<see cref="Missile.TargetG"/>): <c>exp(−0.14 · max(0, g − 2))</c> —
    /// 1.0 at ≤ 2 g (a gentle turn is not a defensive maneuver), 0.57 at 6 g, 0.38 at 9 g.
    /// This is the demoted <c>EvasionFactor</c> (deleted in T2.2(a), which had returned 1.0
    /// for every radar missile): a hard-maneuvering target is a harder kill even when the
    /// miss distance barely widens, because the seeker's CA track follows a smooth turn
    /// well. The peak (not the instantaneous g at the fuze) is used because a pilot's
    /// defensive burst usually ends before the intercept. Monotonic in both the miss
    /// distance and the target g, as the roadmap requires.</para>
    /// </summary>
    internal double TerminalPk(Missile m, Aircraft target, double missDistance)
    {
        var lethal = m.Type.EffectiveLethalRadius;
        var geometry = lethal * lethal / (lethal * lethal + missDistance * missDistance);
        var gFactor = Math.Exp(-0.14 * Math.Max(0.0, m.TargetG - 2.0));
        var pk = m.Type.Pk * geometry * gFactor * _sim.WeatherAt(m.Pos).MissileFactor;
        if (!m.Type.IsRadarGuided)
            pk *= IrRearHemisphereFactor(target, m);
        return MathUtil.Clamp(pk, 0.0, 1.0);
    }

    /// <summary>
    /// The terminal hit probability against a (non-maneuvering) ground target (T3.2(c):
    /// an ARM hitting a SAM site). The same geometry × base-Pk × weather model as
    /// <see cref="TerminalPk"/>, without the defensive-g term (a SAM site does not pull G —
    /// <c>TargetG</c> stays 1.0, so the factor would be a no-op anyway) and without the IR
    /// rear-hemisphere boost (the ARM is radar-guided; aspect does not matter to its seeker).
    /// </summary>
    internal double TerminalPkStatic(Missile m, double missDistance)
    {
        var lethal = m.Type.EffectiveLethalRadius;
        var geometry = lethal * lethal / (lethal * lethal + missDistance * missDistance);
        var gFactor = Math.Exp(-0.14 * Math.Max(0.0, m.TargetG - 2.0));
        return MathUtil.Clamp(m.Type.Pk * geometry * gFactor * _sim.WeatherAt(m.Pos).MissileFactor, 0.0, 1.0);
    }

    /// <summary>
    /// The IR rear-hemisphere factor (T2.2): an IR missile approaching from behind the target
    /// (a tail chase) has a clear view of the target's high-IR-signature tail/engines, so it
    /// is a good kill. The factor boosts the Pk when the missile is in the target's rear
    /// hemisphere (the angle between the target's heading and the direction to the missile is
    /// &gt; 90°). Radar missiles are aspect-insensitive (their seeker sees the whole target),
    /// so they get no such factor.
    /// </summary>
    internal static double IrRearHemisphereFactor(Aircraft target, Missile m)
    {
        var toMissile = m.Pos - target.Pos;
        if (toMissile.Length < 1e-6) return 1.0;
        var cosA = MathUtil.Clamp(Vec3.Dot(Vec3.FromHeading(target.Heading), toMissile.Normalized), -1, 1);
        return cosA < 0 ? 1.25 : 1.0;
    }
}

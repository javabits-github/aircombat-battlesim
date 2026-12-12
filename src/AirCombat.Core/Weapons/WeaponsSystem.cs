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
    private readonly Lethality _lethality;
    private readonly ShotRecorder _shots;
    private readonly Guns _guns;
    private readonly Bombs _bombs;
    private readonly AntiRadiation _antiRadiation;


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

    /// <summary>The battle this system belongs to (the collaborators' shared reference).</summary>
    internal BattleSimulation Sim => _sim;
    internal ShotRecorder Shots => _shots;
    internal Lethality Lethality => _lethality;

    /// <summary>Create the weapons system for a battle.</summary>
    public WeaponsSystem(BattleSimulation sim)
    {
        _sim = sim;
        _lethality = new Lethality(this);
        _shots = new ShotRecorder(this);
        _guns = new Guns(this);
        _bombs = new Bombs(this);
        _antiRadiation = new AntiRadiation(this);
    }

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
    /// Launch an ARM at a ground emitter if the launcher carries one and the emitter is in
    /// envelope. Delegates to <see cref="AntiRadiation"/> (J1); the gate and the aim use the
    /// RWR's estimated emitter position (honest sensing).
    /// </summary>
    public bool TryLaunchArm(Aircraft launcher, int emitterId, Vec3 emitterEstimate, MissileType type)
        => _antiRadiation.TryLaunchArm(launcher, emitterId, emitterEstimate, type);

    /// <summary>
    /// Release a bomb at an enemy ground target if the launcher carries one. Delegates to
    /// <see cref="Bombs"/> (J1); the release decision (the CCIP-style gate) is the pilot's.
    /// </summary>
    public bool TryDropBomb(Aircraft launcher, int targetId, MissileType type)
        => _bombs.TryDropBomb(launcher, targetId, type);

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
    /// Gun attack: fire real projectile rounds if the target is in range and aspect.
    /// Delegates to <see cref="Guns"/> (J1); returns whether any rounds were fired this call.
    /// </summary>
    public bool FireGuns(Aircraft shooter, Contact targetContact, double dt)
        => _guns.FireGuns(shooter, targetContact, dt);

    /// <summary>
    /// Advance all live gun rounds and resolve their swept hits. Delegates to
    /// <see cref="Guns"/> (J1).
    /// </summary>
    public void StepBullets(double dt) => _guns.StepBullets(dt);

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
                _bombs.StepBomb(m, dt);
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
                _antiRadiation.UpdateArmTarget(m);

            // T3.2(c): the target resolves to an aircraft OR a ground unit (a SAM site). An
            // anti-radiation missile (an ARM) can home on a ground emitter; a normal
            // missile's target is always an aircraft, for which the ground lookup returns
            // null and the behaviour is unchanged.
            var target = MissileTargets.Of(_sim, m);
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
                    var orig = m.OriginalTargetId is { } oid ? MissileTargets.ById(_sim, oid) : null;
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
                    if (_antiRadiation.IsBeacon(m, target!))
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
                                _shots.RecordLockLoss(m, lockTarget);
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
                _shots.RecordShot(m, ShotOutcome.TerrainImpact, null);
                continue;
            }

            // X13: a missile that leaves the battle area is out of the battle — destroy it
            // rather than letting it fly outside the map until its fuel runs out.
            if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {LauncherName(m)} left the battle area");
                _shots.RecordShot(m, ShotOutcome.LeftArea, null);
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
                _shots.RecordShot(m, outOfEnergy ? ShotOutcome.OutOfEnergy : ShotOutcome.Expired, null);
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
                        WeaponsGeometry.PointToSegment(a.PrevPos, prev, m.Pos),
                        WeaponsGeometry.PointToSegment(a.Pos, prev, m.Pos)),
                    Math.Min(
                        WeaponsGeometry.PointToSegment(prev, a.PrevPos, a.Pos),
                        WeaponsGeometry.PointToSegment(m.Pos, a.PrevPos, a.Pos)));
            }
            else
            {
                fuseDist = WeaponsGeometry.PointToSegment(target!.Pos, prev, m.Pos);
            }

            if (fuseDist < m.Type.Proximity)
            {
                m.State = MissileState.Dead;
                var displayName = target is Aircraft ac ? ac.Callsign : target!.Name;
                var pk = target is Aircraft a2 ? _lethality.TerminalPk(m, a2, fuseDist) : _lethality.TerminalPkStatic(m, fuseDist);
                if (_sim.Rng.NextDouble() < pk)
                {
                    // W3(b): the consequence of a successful roll is the detonation
                    // distance — inside the warhead's lethal radius it is a kill, not a
                    // wound (see the ApplyMissileHit* helpers).
                    var killed = target is Aircraft a3
                        ? _lethality.ApplyMissileHitOnAircraft(a3, fuseDist, m.Type, LauncherName(m))
                        : target is GroundUnit g3
                            ? _lethality.ApplyMissileHitOnGround(g3, fuseDist, m.Type, LauncherName(m))
                            : false;
                    _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} hit {displayName}");
                    _shots.RecordShot(m, killed ? ShotOutcome.Kill : ShotOutcome.Hit, fuseDist);
                }
                else
                {
                    _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} missed {displayName}");
                    _shots.RecordShot(m, ShotOutcome.Miss, fuseDist);
                }
            }
        }

        _sim.Missiles.RemoveAll(m => m.State == MissileState.Dead);
    }

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal bool ApplyMissileHitOnAircraft(Aircraft target, double fuseDist, MissileType type, string sourceName)
        => _lethality.ApplyMissileHitOnAircraft(target, fuseDist, type, sourceName);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal bool ApplyMissileHitOnGround(GroundUnit target, double fuseDist, MissileType type, string sourceName)
        => _lethality.ApplyMissileHitOnGround(target, fuseDist, type, sourceName);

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


    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal double TerminalPk(Missile m, Aircraft target, double missDistance)
        => _lethality.TerminalPk(m, target, missDistance);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal double TerminalPkStatic(Missile m, double missDistance)
        => _lethality.TerminalPkStatic(m, missDistance);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal static double IrRearHemisphereFactor(Aircraft target, Missile m)
        => Lethality.IrRearHemisphereFactor(target, m);

}

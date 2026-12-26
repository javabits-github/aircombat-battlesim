using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Missile guidance (J1): the per-tick fly-out - seeker track acquisition, midcourse
/// datalink guidance, the pitbull fallback, loft, the energy/speed integration, the swept
/// proximity fuse, and the terminal-Pk roll (via <see cref="Lethality"/>); plus the
/// proportional-navigation steer. Extracted from <see cref="WeaponsSystem"/>.
/// </summary>
internal sealed class MissileGuidance
{
    private readonly WeaponsSystem _weapons;
    private readonly BattleSimulation _sim;

    /// <summary>
    /// How long (s) the seeker may lose the target before its track is considered stale
    /// and re-acquired from scratch on re-entry (L15).
    /// </summary>
    private const double StaleTrackGap = 1.0;

    /// <summary>
    /// The illumination gimbal limit (rad) of an aircraft radar guiding a semi-active
    /// missile (T4.1b). A SARH missile homes on the *reflection* of its launcher's radar
    /// energy, so the launcher must keep its radar transmitting with the target inside the
    /// antenna's gimbal - +/-60° is the representative fighter set. A launcher that turns
    /// cold, beams, or loses its own radar picture loses the shot; a fire-and-forget ARH
    /// (the AIM-120D) does not pay this cost. Without it, a SARH shooter that cranks or
    /// evades keeps guiding a missile it is no longer illuminating, erasing the active
    /// radar's core advantage.
    /// </summary>
    private const double IlluminationGimbal = 1.05; // ~60°

    internal MissileGuidance(WeaponsSystem weapons)
    {
        _weapons = weapons;
        _sim = weapons.Sim;
    }

    /// <summary>
    /// The launcher's current radar contact on the missile's target, for midcourse
    /// guidance - or null if the missile can no longer be guided: it is not radar-guided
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
            // I2: a ship-launched SAM's launcher is a ship (the surface-launcher flag
            // routes it here) - its midcourse updates come from the ship's own fire-
            // control picture, exactly like the ground site's. Ids are battle-wide
            // unique, so the ground lookup above never resolves a ship id (and the
            // ship lookup never resolves a ground id): the existing paths are unchanged.
            var ship = _sim.GetShip(m.LauncherId);
            if (ship is { Alive: true })
                return ship.Contacts.FirstOrDefault(c => c.TargetId == targetId);
            return null;
        }
        var launcher = _sim.GetAircraft(m.LauncherId);
        if (launcher is not { Alive: true }) return null;
        // A semi-active (SARH) missile is guided by the launcher's *own* radar
        // illumination, not by the faction's data-linked picture: the radar must be
        // transmitting and the target must be inside the antenna's gimbal limit. A
        // launcher that turns cold, beams, or hands the target to a wingman loses the
        // shot - the cost of SARH that a fire-and-forget ARH never pays (T4.1b). An
        // active (ARH) missile keeps the launcher's contact list, which includes the
        // data link: a networked picture can still feed its midcourse updates.
        if (m.Type.IsSemiActive)
        {
            if (!launcher.RadarOn) return null;
            // The illumination must be a *radar* return, not a passive (visual/IR/IRST)
            // track: a semi-active missile homes on the reflection of the radar, so a
            // launcher with the radar on but only a passive track on the target cannot
            // guide it. (A coasted radar track still counts - the missile homes on the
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

    /// <summary>Advance all live missiles and resolve hits, decoys and expiries.</summary>
    public void StepMissiles(double dt)
    {
        foreach (var m in _sim.Missiles)
        {
            if (m.State == MissileState.Dead) continue;
            m.Age += dt;

            // The load factor is the guidance turn command: it is only defined for the tick
            // that runs a steer. Reset it to the straight-flight value (1 g - the same
            // convention Steer uses for a collision-course fly-out) so a tick that does
            // *not* steer - a decoy coast, a dead target, a midcourse coast, the post-burnout
            // Coast state - does not carry the previous turn's load into the drag model. A
            // missile that stops commanding a turn relaxes to straight flight; it does not
            // sustain the old load and keep paying the induced drag (K*cl^2) for a turn it is
            // not making. Steer overwrites this whenever it steers, so a maneuvering missile
            // is unaffected. This also aligns the fly-out with the gate's Intercept, which
            // recomputes its load factor every step and never freezes one - without it a
            // missile decoyed mid-turn coasts while bleeding speed at its old turn's drag.
            m.LoadFactor = 1.0;

            // C5: a bomb is a gravity-delivered munition - no motor, no guidance, no
            // seeker, no proximity fuse. It falls ballistically (the trapezoidal update
            // in StepBomb is exact for constant gravity and matches the closed-form
            // release solution the pilot computes) and detonates on terrain impact - an
            // impact fuze spraying its blast over the ground units within the radius.
            // It bypasses the guidance/target/fuze machinery below entirely: a bomb
            // never steers, never decoys, and is never intercepted by the seeker logic.
            if (m.Type.IsBomb)
            {
                _weapons.Bombs.StepBomb(m, dt);
                continue;
            }

            // T3.2(c) ARM: a pure ARM (air-launched, anti-radiation) homes on the best
            // radiating emitter (a ground SAM site, or a radiating aircraft) - ground-first,
            // then nearest. It keeps its current target while that is still a live emitter of
            // the opposing faction; otherwise it re-selects (or goes dark and coasts if none
            // is in range). This runs before the target is resolved so the seeker sees the
            // (possibly new) target. A ground-launched anti-radiation missile (a SAM) does
            // not re-select - its target is fixed; it only gains the home-on-jam lock below.
            if (m.Type.IsAntiRadiation && !m.LauncherIsGround)
                _weapons.AntiRadiation.UpdateArmTarget(m);

            // T3.2(c) + I2: the target resolves to an aircraft, a ground unit (a SAM
            // site), or a ship (an AShM's surface target). An anti-radiation missile (an
            // ARM) can home on a ground emitter; a normal missile's target is an aircraft
            // or (I2) a ship, for which the other lookups return null and the behaviour is
            // unchanged.
            var target = MissileTargets.Of(_sim, m);
            var targetAlive = target is { Alive: true };

            // T2.2(c): track the peak load factor the target has pulled since launch.
            // The terminal Pk is scaled by this (TerminalPk). A peak - not the
            // instantaneous g at the fuze - because a pilot's defensive burst (a 3-8 s
            // hard turn) usually ends before the intercept: at the moment the fuze fires
            // the target is often flying straight again, but it was a hard-maneuvering
            // defender during the engagement. The flight model rate-limits bank, so a
            // sub-second spike cannot inflate the peak; the 10 g cap is a safety margin
            // (no aircraft sustains more than its structural limit, ~7-9 g).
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
                // cannot re-acquire and stays decoyed (coasts off) - matching the older
                // and semi-active seekers that lock onto the decoy and are lost.
                if (m.Type.ReacquireDelay > 0 && m.Age - m.DecoyAge >= m.Type.ReacquireDelay)
                {
                    // T3.2(c): resolve through the unified lookup - an ARM that re-selected
                    // onto a ground emitter re-acquires it; the aircraft-only lookup of
                    // before would have failed for a ground target.
                    var orig = m.OriginalTargetId is { } oid ? MissileTargets.ById(_sim, oid) : null;
                    if (orig is { Alive: true })
                    {
                        // Q4: the seeker re-locks the original target if its *predicted*
                        // position (the last track coasted forward on its velocity, or the
                        // true position if it holds no track) is within seeker range - not the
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
                // into its own track and steers on the estimate - honest, so sensor error
                // propagates through the whole shot. Beyond it the missile is on midcourse
                // guidance; if the datalink picture is lost it goes pitbull (inertial
                // flight to the last intercept solution) until the seeker activates; with
                // neither it coasts straight on its last velocity.
                // Q4: the seeker gates on its own *estimate* of the target's range, not the
                // true distance. While it is actively tracking (a fresh track) it uses the
                // track's position - a tight CA estimate a few metres from truth, so the gate
                // barely moves. When the track is stale or absent (the seeker has been in
                // midcourse, or this is the first tick) it falls back to the true distance to
                // (re-)acquire - a single bootstrap read, like the IR sensor's first tick.
                var trackFresh = m.SeekerTrack is { HasFix: true } t && m.Age - t.LastTime <= StaleTrackGap;
                var seekerPos = trackFresh ? m.SeekerTrack!.Position : target!.Pos;
                var dist = (seekerPos - m.Pos).Length;
                // The launcher's radar picture on the target (null if the launcher can no
                // longer see it - out of range/aspect, jammed past burn-through, or dead).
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
                // F1: the seeker gimbal - the seeker is fixed on the missile's axis and can
                // only track while the target stays inside its field of regard (the cone
                // around that axis, <see cref="MissileType.GimbalLimit"/>). A hard break at
                // close range or an overshoot swings the LOS outside the cone: the seeker
                // loses lock and the missile falls through to the guidance fallbacks below
                // (midcourse datalink for a radar-guided missile, pitbull, or a coast); the
                // seeker re-acquires when the target re-enters the cone (the range gate and
                // the stale-track reset above are the re-acquire window). One policy source
                // (the B1 lesson): the gate's two-body prediction asks the same test.
                //
                // The cone is taken on the *true* target direction, not the seeker's
                // estimate: the gimbal is a mechanical field-of-regard limit - a geometric
                // fact about where the seeker can point relative to the missile's axis -
                // not a sensor measurement (the range gate above stays on the estimate;
                // that is the acquisition story). The gate knows only the true state too,
                // so the two sides ask the test on identical inputs.
                var inGimbal = WeaponsGeometry.SeekerInGimbal(
                    m.Vel, target!.Pos - m.Pos, m.Type.GimbalLimit);
                // H3: cloud occlusion - an IR seeker cannot see through cloud (the same
                // optical physics the H2 sensor gate applies to the launcher's eye and
                // IRST): a cloud cell on the missile->target ray blinds the seeker, and the
                // missile falls through to the guidance fallbacks below - an IR missile (no
                // datalink, no pitbull) coasts straight on its last velocity, exactly as a
                // gimbal break or a lost illumination does. The seeker re-acquires when the
                // ray clears (the range gate and the stale-track reset above are the
                // re-acquire window - one policy source, the B1 lesson). Radar seekers are
                // all-weather and pass through: the check short-circuits before the
                // geometry, so a radar-guided missile never pays for the cells.
                var seekerBlocked = !m.Type.IsRadarGuided
                    && _sim.Weather.OpticallyBlocked(m.Pos, target!.Pos);
                if (dist <= m.Type.SeekerRange && seekerLive && inGimbal && !seekerBlocked)
                {
                    m.PitbullActive = false; // the seeker has taken over; leave pitbull
                    // The seeker's position error: a small base (the data's SeekerError, a few
                    // metres - a real seeker is a precision instrument) plus a slow range term
                    // (0.2 m per km). The range term is deliberately gentle so the error stays
                    // *below* the proximity-fuse radius (18-30 m) across the whole seeker
                    // range: the adaptive CA filter then tracks a maneuvering target tightly
                    // and the missile actually gets inside the fuse. The dominant failure
                    // factors are the missile's turn-rate limit and the target's evasion, not
                    // seeker noise - matching how real shots are lost.
                    var err = m.Type.SeekerError + dist * 0.0002;
                    // T3.2(c): a radiating emitter is a strong, bright signal - the seeker
                    // locks onto it tightly (a fixed, range-independent error) instead of the
                    // noisy RCS return that degrades with distance. For a ground-launched
                    // missile this is home-on-jam (the target's jammer beacons it); for an
                    // ARM it is the clean lock on the emitter it is homing on.
                    if (_weapons.AntiRadiation.IsBeacon(m, target!))
                        err = m.Type.SeekerError * 0.5;
                    if (m.SeekerTrack == null || m.Age - m.SeekerTrack.LastTime > StaleTrackGap)
                    {
                        // The target was out of range for a while; the track's last fix is
                        // stale and predicting over the gap would cause a wild steer on
                        // re-acquisition. Re-acquire from scratch (L15) - unless the last
                        // guidance estimate is fresh, in which case seed the track with it:
                        // the midcourse picture already carries the target's velocity, and a
                        // cold track would zero it (the acquisition transient - the guidance
                        // law amplifies the zero-velocity error into a large wrong-way
                        // command). A stale estimate (a decoy gap longer than the track's
                        // own) is worse than none and keeps the cold re-acquire.
                        var track = new KalmanTrack(err);
                        if (m.HasEstimate && m.Age - m.LastEstTime <= StaleTrackGap)
                            // Seed the raw estimate at its own time base: the fix landing this
                            // very tick propagates the state across the gap exactly once (the
                            // filter's own Predict) - extrapolating here too would double-count
                            // the crossing (and duplicate Predict's dynamics in the caller).
                            track.Seed(m.LastEstPos, m.LastEstVel, m.LastEstAcc, m.LastEstTime);
                        m.SeekerTrack = track;
                    }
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
                    // intercept solution is its current position - no velocity/acceleration lead.
                    // Leading a stationary target on the filter's vel/acc estimates (which wobble
                    // around zero and are amplified by the time-to-go) would aim the missile tens
                    // of metres off. Aircraft and mobile ground vehicles still get the full lead.
                    var stationary = target!.Kind == EntityKind.GroundStation;
                    // Lever 3 (decision point 9): the seeker's lock efficiency - read on the
                    // *true* geometry, the same basis as the gimbal above (a capability limit of
                    // the seeker set by the actual kinematics, not a sensor estimate: the Doppler
                    // gate acts on the real return's range rate, and the defender's notch is a
                    // kinematic fact). A radar seeker's gate loses the target when the range rate
                    // falls into the notch (a held break); an IR seeker is notch-resistant. The
                    // lock gates the PN authority in Steer; a closing aspect (the range rate large)
                    // holds full lock, so head-on/tail geometries - and a stationary ground target
                    // the missile is closing on - are untouched. Deterministic (no RNG): a pure
                    // function of the true state, so the battle's RNG stream is unchanged.
                    var trueLos = target!.Pos - m.Pos;
                    var radialTrue = Vec3.Dot(target!.Velocity - m.Vel, trueLos / Math.Max(1.0, trueLos.Length));
                    var lockEff = SeekerLock.Efficiency(m.Type.IsRadarGuided, radialTrue);
                    if (stationary || m.SeekerTrack.HasVelocityEstimate)
                    {
                        var leadVel = stationary ? Vec3.Zero : m.SeekerTrack.Velocity;
                        var leadAcc = stationary ? Vec3.Zero : m.SeekerTrack.Acceleration;
                        Steer(m, m.SeekerTrack.Position, leadVel, leadAcc, dt, lockEfficiency: lockEff);
                    }
                    // Else: the track's very first fix carries no velocity (a cold track knows
                    // position only) - hold the steer this one tick rather than feed the PN law
                    // a zero-velocity estimate. The error is amplified by N*Vc/dist into a large
                    // wrong-way command, worst at close range (measured: a 395 m/s error at
                    // 282 m -> a 3729 m/s^2 command, a 50 g slam that bled the missile out and
                    // oscillated past the fuse). The missile keeps its last velocity while the
                    // second fix's two-point velocity arrives; a seeded track (the midcourse
                    // handoff) carries a velocity from the start and steers immediately.
                }
                else
                {
                    // Midcourse guidance: a radar-guided missile is steered by the
                    // launcher's radar via datalink until its own seeker activates. The
                    // launcher's contact (computed above) is an *estimate* (honest sensing -
                    // the missile never sees the target's true state), so the midcourse
                    // updates carry the same sensor error as the launcher's radar. A
                    // semi-active missile that lost the launcher's illumination reaches here
                    // with a null contact and goes pitbull (or coasts) - it cannot home on its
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
                        // missile flies to a *fixed* intercept point - the last guidance
                        // estimate extrapolated to the intercept, computed ONCE when the
                        // link dropped - instead of coasting straight on a stale velocity.
                        // A real missile keeps flying to where its target was last predicted
                        // to be after the datalink drops ("go pitbull").
                        //
                        // The point is fixed (not re-aimed every tick): a shot that was
                        // already on a clean closing path stays on it (the fixed point is
                        // where it was already aiming, so the steer is ~0 - no over-correction),
                        // while an off-course shot turns once toward the intercept solution.
                        if (!m.PitbullActive)
                        {
                            // Diagnostic: record why the datalink picture was lost. The record's
                            // RCS/jamming terms are defined for an aircraft target; a ground
                            // target (an ARM that re-selected onto an emitter) has no RCS
                            // return to report, so it is not recorded.
                            if (target is Aircraft lockTarget)
                                _weapons.Shots.RecordLockLoss(m, lockTarget);
                            var dtSince = m.Age - m.LastEstTime;
                            var estPos = m.LastEstPos + m.LastEstVel * dtSince + m.LastEstAcc * (dtSince * dtSince * 0.5);
                            var tGo = Math.Max(1.0, (estPos - m.Pos).Length) / Math.Max(1.0, m.Speed);
                            m.PitbullPoint = estPos + m.LastEstVel * tGo + m.LastEstAcc * (tGo * tGo * 0.5);
                            m.PitbullActive = true;
                        }
                        // Steer toward the fixed point (zero target velocity/accel -> fly
                        // straight to it; record: false keeps the last estimate untouched).
                        Steer(m, m.PitbullPoint, Vec3.Zero, Vec3.Zero, dt, record: false);
                    }
                    // else: no midcourse updates and no estimate yet - coast straight (Vel unchanged).
                }
            }

            // T2.1c: loft - a long shot climbs at LoftAngle through the whole burn (boost +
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

            // T2.1: integrate the energy (thrust - drag - gravity) after the guidance has
            // set the direction and load factor, so the drag sees the turn. A no-op for the
            // legacy constant-speed model. This runs before the position update so the
            // missile moves at its new speed this tick.
            MissileKinematics.StepSpeed(m, dt, _sim.WeatherAt(m.Pos));

            var prev = m.Pos;
            m.Pos = m.Pos + m.Vel * dt;

            // F0: the endgame instrumentation's closest-approach tracker. A dimensional
            // aircraft uses a certified cutoff query: on the first tick the current oriented
            // endpoint is the cutoff, and a +infinity result therefore proves that endpoint
            // is the tick minimum. On later ticks the cutoff is the larger of the proximity
            // fuze and the existing whole-flight minimum; +infinity then proves that neither
            // the fuze nor the tracker can improve. A finite result is an actual synchronized
            // measurement, never a sentinel substituted for one. The accumulator never feeds
            // back into flight or RNG and runs before the terrain / area / expiry exits.
            double? sweptAircraftDistance = null;
            double? trackerAircraftDistance = null;
            if (targetAlive && target is Aircraft aircraft)
            {
                if (aircraft.Model.HasDimensions)
                {
                    var endpointDistance = WeaponsGeometry.PointToAircraft(m.Pos, aircraft);
                    var previousBest = m.MinDistToTarget;
                    // Telemetry may reject only below the larger of the fuze and the previous
                    // best. The fuze threshold remains separate: a telemetry-tolerance stop
                    // above the fuze radius must never suppress a strict fuze crossing.
                    var telemetryCutoff = previousBest is { } best
                        ? Math.Max(m.Type.Proximity, best)
                        : Math.Max(m.Type.Proximity, endpointDistance);
                    var measured = WeaponsGeometry.SweptDistanceToAircraft(
                        prev, m.Pos, aircraft, telemetryCutoff, m.Type.Proximity, out var certified);
                    if (!certified)
                    {
                        // Finish returns an actual sampled distance for an inconclusive search.
                        // Keep it for telemetry and use the same strict comparison as every
                        // other geometry path. On the first tick, retain the endpoint witness:
                        // if it is already inside the fuze, an exhausted search must not hide
                        // that known crossing. An outside sample still cannot invent a hit.
                        var sampled = previousBest is null
                            ? Math.Min(measured, endpointDistance)
                            : measured;
                        sweptAircraftDistance = sampled;
                        trackerAircraftDistance = sampled;
                    }
                    else if (measured is { } swept && !double.IsPositiveInfinity(swept))
                    {
                        sweptAircraftDistance = swept;
                        trackerAircraftDistance = swept;
                    }
                    else if (previousBest is null)
                    {
                        // Certified outside the endpoint cutoff: the endpoint is an actual
                        // sample and therefore the first-tick minimum (including a zero fuze).
                        sweptAircraftDistance = endpointDistance;
                        trackerAircraftDistance = endpointDistance;
                    }
                    else
                    {
                        // Certified outside both the fuze and the previous whole-flight best.
                        // Keep the sentinel for the fuze below, but do not update telemetry.
                        sweptAircraftDistance = double.PositiveInfinity;
                    }
                }
                else
                {
                    // The exact synchronized center path is cheap; no cutoff is needed.
                    sweptAircraftDistance = WeaponsGeometry.SweptDistanceToAircraft(prev, m.Pos, aircraft);
                    trackerAircraftDistance = sweptAircraftDistance;
                }
            }
            if (targetAlive)
            {
                if (target is Aircraft)
                {
                    if (trackerAircraftDistance is { } distToTarget
                        && !double.IsPositiveInfinity(distToTarget)
                        && (m.MinDistToTarget is null || distToTarget < m.MinDistToTarget))
                    {
                        m.MinDistToTarget = distToTarget;
                    }
                }
                else
                {
                    // Ground units and ships retain the legacy endpoint tracker, updated on
                    // every live-target tick (not just the first one).
                    var distToTarget = (target!.Pos - m.Pos).Length;
                    if (m.MinDistToTarget is null || distToTarget < m.MinDistToTarget)
                        m.MinDistToTarget = distToTarget;
                }
            }
            // The range budget is consumed at the *actual* speed (T2.1): with the energy
            // model the missile's speed varies (it accelerates under thrust, decays under
            // drag and gravity), so the distance travelled is the real speed, not the
            // design value. The legacy constant-speed model still burns the budget at the
            // design rate (L14): right after an air launch the missile's real speed is
            // higher (it inherits the launcher's velocity) until Steer snaps it back, but
            // the energy budget burns at the design rate, so the flight lasts the
            // MaxRange/Speed the data implies instead of ending early.
            m.Travelled += (MissileKinematics.HasEnergyModel(m.Type) ? m.Speed : m.Type.Speed) * dt;

            // I2: an AShM diving on a sea-skimming ship can reach the waterline in the same
            // tick it closes inside the fuze radius. The terrain exit below would log that
            // as a miss ("hit the ground") before the swept fuze (further down) rolls - but a
            // detonation inside the fuze radius is a hit, not a terrain impact. So a live
            // ship target whose swept path this tick is inside the (armed) fuze radius skips
            // the terrain exit and falls through to the fuze block, which resolves it: the
            // guard is *exactly* the fuze's own condition for a ship target (a
            // point-vs-segment distance to the hull), so the fall-through always detonates -
            // the missile never tunnels under the water's surface with a ship inside its fuse.
            // Unarmed ships / air / ground targets are untouched (the guard is ship-only), so
            // the four air legs' fly-outs are bit-identical.
            var shipFuzePending = target is Ship fuzeShip && fuzeShip.Alive
                && m.Age >= m.Type.FuzeArmTime
                && WeaponsGeometry.PointToSegment(fuzeShip.Pos, prev, m.Pos) < m.Type.Proximity;

            // X13: a missile that strikes the ground is destroyed (it can't fly through a
            // mountain). Aircraft get this terrain check in the flight model; projectiles
            // previously ignored it and flew through terrain until their fuel ran out.
            if (!shipFuzePending && m.Pos.Z <= _sim.Area.Terrain.HeightAt(m.Pos.X, m.Pos.Y))
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {_weapons.LauncherName(m)} hit the ground");
                _weapons.Shots.RecordShot(m, ShotOutcome.TerrainImpact, null);
                continue;
            }

            // X13: a missile that leaves the battle area is out of the battle - destroy it
            // rather than letting it fly outside the map until its fuel runs out.
            if (m.Pos.X < 0 || m.Pos.X > _sim.Area.Width || m.Pos.Y < 0 || m.Pos.Y > _sim.Area.Depth)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} from {_weapons.LauncherName(m)} left the battle area");
                _weapons.Shots.RecordShot(m, ShotOutcome.LeftArea, null);
                continue;
            }

            // T2.1: the end condition. With the energy model a missile is "out of energy"
            // when its propellant is exhausted and its speed has fallen below the floor -
            // the physical replacement for the range timer. The MaxRange is kept as a hard
            // cap (a missile can't fly further than its energy budget implies). The legacy
            // constant-speed model (IsExhausted is false) uses the range timer alone.
            var outOfEnergy = MissileKinematics.IsExhausted(m);
            if (outOfEnergy || m.Travelled > m.Type.MaxRange)
            {
                m.State = MissileState.Dead;
                _sim.RaiseEvent(SimEventType.Miss,
                    $"{m.Type.Name} from {_weapons.LauncherName(m)} {(outOfEnergy ? "ran out of energy" : "expired")}");
                _weapons.Shots.RecordShot(m, outOfEnergy ? ShotOutcome.OutOfEnergy : ShotOutcome.Expired, null);
                continue;
            }

            if (!targetAlive) continue; // coast until fuel runs out

            // Swept proximity fuse. For an aircraft target, test the missile's path segment
            // this tick against the target's true swept airframe (its start->end center path
            // and, when available, its start->end attitude), so a fast missile cannot tunnel
            // through the fuselage or wing between ticks. A declared envelope uses exact
            // oriented-box geometry at fixed orientation and certified synchronized geometry
            // while it rotates; a zero-dimension synthetic model retains center-point
            // semantics with synchronized segment geometry. The same distance drives the
            // fuze, Pk, damage, and telemetry, so those records cannot disagree about whether
            // the target entered the warhead's gate.
            // For a ground unit (a SAM site) or a ship (I2) - static or slowly mobile - a
            // path-vs-point check against its position suffices (T3.2(c): an ARM can hit a
            // ground emitter; I2: an AShM can hit a ship).
            var distance = target is Aircraft a
                ? sweptAircraftDistance ?? WeaponsGeometry.SweptDistanceToAircraft(prev, m.Pos, a)
                : WeaponsGeometry.PointToSegment(target!.Pos, prev, m.Pos);

            // F3: the proximity fuze is armed by the setback delay - a missile that reaches
            // the fuze radius before its fuze has armed flies past it undetonated. Under the
            // launch gates (the IR MinLaunchRange, the universal 100 m floor, the SAM site's
            // 200 m floor) the delay is inert for every air-launched shot; it binds only where
            // a gate allows a launch close enough that the fuze cannot arm before the missile
            // reaches the target (the FuzeArmTime is 0 = armed at launch for the shipped types
            // whose gates already carry the arming).
            // A certified rejection (+infinity) never takes this branch. An inconclusive
            // rotating search still uses its actual sampled distance and the strict fuze
            // comparison; it is never converted into an artificial hit.
            if (distance < m.Type.Proximity && m.Age >= m.Type.FuzeArmTime)
            {
                m.State = MissileState.Dead;
                var displayName = target is Aircraft ac ? ac.Callsign : target!.Name;
                var pk = target is Aircraft a2 ? _weapons.Lethality.TerminalPk(m, a2, distance) : _weapons.Lethality.TerminalPkStatic(m, distance);
                if (_sim.Rng.NextDouble() < pk)
                {
                    // W3(b): the consequence of a successful roll is the detonation
                    // distance - inside the warhead's lethal radius it is a kill, not a
                    // wound (see the ApplyMissileHit* helpers). The record follows the
                    // outcome kind: an aircraft shoot-down is a Kill, but a mission kill
                    // (the fuze crossing the pilot / flight-controls subsystem) is a crash,
                    // not a shoot-down, so it records as a Hit (the mission-kill accounting
                    // fix, 2026-12-16); ground / ship resolutions are unchanged.
                    var outcome = ShotOutcome.Hit;
                    // The structural damage this hit removes: the Integrity delta across
                    // the lethality call - what the target actually absorbed (a wound's
                    // 0.5-0.9 integrity, a kill's full remaining integrity), clamped at
                    // zero. Read-only state: it never feeds the physics (the Shot
                    // diagnostic contract), and the same object reference is read after
                    // the call, so the delta cannot drift from the damage applied.
                    var integrityBefore = target!.Integrity;
                    if (target is Aircraft a3)
                    {
                        var hit = _weapons.Lethality.ApplyMissileHitOnAircraft(a3, distance, m.Type, _weapons.LauncherName(m));
                        outcome = hit == DamageOutcome.Shootdown ? ShotOutcome.Kill : ShotOutcome.Hit;
                    }
                    else if (target is GroundUnit g3)
                    {
                        if (_weapons.Lethality.ApplyMissileHitOnGround(g3, distance, m.Type, _weapons.LauncherName(m)))
                            outcome = ShotOutcome.Kill;
                    }
                    else if (target is Ship s3)
                    {
                        if (_weapons.Lethality.ApplyMissileHitOnShip(s3, distance, m.Type, _weapons.LauncherName(m)))
                            outcome = ShotOutcome.Kill;
                    }
                    var damage = Math.Max(0.0, integrityBefore - target.Integrity);
                    _sim.RaiseEvent(SimEventType.Hit, $"{m.Type.Name} hit {displayName}");
                    // I3: a missile that hits an aircraft of its own coalition is blue-on-blue
                    // (fratricide) - the consequence of engaging an unknown / civilian contact
                    // under a weapons-free ROE. Only when the IFF model is on (off, missiles
                    // only ever target the other coalition, so this never fires).
                    if (_sim.IffEnabled && target is Aircraft fratTarget && m.Faction == fratTarget.Faction)
                        _sim.RaiseEvent(SimEventType.Fratricide,
                            $"{m.Type.Name} hit {fratTarget.Callsign} — friendly fire (same coalition)");
                    // F0: the record carries the exact Pk the roll was tested against;
                    // the damage column carries the structural delta the hit removed.
                    _weapons.Shots.RecordShot(m, outcome, distance, pk, damage > 0 ? damage : null);
                }
                else
                {
                    _sim.RaiseEvent(SimEventType.Miss, $"{m.Type.Name} missed {displayName}");
                    _weapons.Shots.RecordShot(m, ShotOutcome.Miss, distance, pk);
                }
            }
        }

        _sim.Missiles.RemoveAll(m => m.State == MissileState.Dead);
    }

    /// <summary>
    /// Proportional-navigation guidance (T4.3(a)): steer the missile's velocity toward the
    /// PN command acceleration (<see cref="GuidanceLaw"/>: <c>N*V_c*λ̇</c> - the LOS rate
    /// taken directly from the guidance estimate's relative motion, scaled by the closing
    /// velocity), computed from the estimate (<paramref name="estPos"/> +
    /// <paramref name="estVel"/>), not the target's true state. This is what makes the
    /// honest launch aim actually cause misses - the missile steers on its own (noisy)
    /// estimate. The law nulls the line of sight (a collision-course fly-out) instead of
    /// extrapolating an intercept point over the time-to-go - the lead-point steer it
    /// replaced predicted the intercept with the CA model over the closing-scaled
    /// time-to-go (P3's turn compensation, the T4.1a fidelity fixes); PN gets the same
    /// turn compensation from the measured LOS rate, which is what makes a high-crossing
    /// shot's miss distance fall. The CA acceleration estimate (<paramref
    /// name="estAcc"/>) stays part of the seeker model - it is recorded for the pitbull's
    /// fixed-point extrapolation - but is no longer extrapolated into the steer. Shared by
    /// the terminal seeker (the Kalman track), midcourse guidance (the launcher's radar
    /// contact), and the pitbull (the fixed intercept point, with zero velocity /
    /// acceleration - PN flies it too: straight on when aligned, turning back onto it when
    /// off course). When <paramref name="record"/> is true (the default) the estimate is
    /// stored as the missile's last guidance estimate - the pitbull's starting point; the
    /// pitbull passes false so it does not overwrite it.
    ///
    /// <para>T2.1: the turn is capped by the <b>aerodynamic g limit</b> at the missile's
    /// current altitude (the air can only support so many g), and the speed is preserved -
    /// the energy is integrated by <see cref="MissileKinematics.StepSpeed"/>. For the legacy
    /// constant-speed model (a type without the energy fields) the turn is capped by the
    /// type's limit and the speed is reset to the design value with a small R6 bleed.</para>
    /// </summary>
    private void Steer(Missile m, Vec3 estPos, Vec3 estVel, Vec3 estAcc, double dt, bool record = true,
        double lockEfficiency = 1.0)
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

        // T4.3(a): proportional navigation. The command is the PN acceleration -
        // N*V_c*λ̇, the LOS rate taken directly from the guidance estimate's relative
        // motion - not a lead point extrapolated over the time-to-go: the law nulls the
        // line of sight (a collision-course fly-out) instead of chasing a predicted
        // intercept. The seeker track supplies the relative motion (its position +
        // velocity). The closing-speed clamp (floored - see GuidanceLaw) lives in the law:
        // a non-closing aspect gets a reduced residual command instead of a reversed one, so
        // an overshooting missile keeps a beam-turn authority and dies in the engagement
        // area instead of flying straight past.
        //
        // F2: the law is *completed* with a lead bias on a starved aspect. The CA acceleration
        // estimate (estAcc) - which T4.3(a) had parked as pitbull-only - now feeds the lead
        // point's near-fuze extrapolation inside the law (it is bounded: it only multiplies a
        // small near-fuze time-to-go, and the midcourse/pitbull pass zero). On a closing aspect
        // the bias is zero and the command is pure PN, bit-identical to T4.3(a); on a beam it
        // turns the starved residual into a commitment onto the predicted intercept point.
        //
        // F2: the energy-aware turn budget - the bias is a *sustained* commitment, bounded by
        // the load the missile's energy state can pay for (the thrust-drag balance g, the
        // missile analogue of the aircraft's sustained bank, T4.2c). Induced drag scales with
        // n^2: a commitment flown at the aero limit bleeds the missile out before it reaches
        // the intercept (measured: a 90° beam commit cost 1372 -> 124 m/s and expired 7 km
        // short). Boost - the motor pays for the turn; sustain - the budget is what the thrust
        // balances, so the missile holds speed while it commits; coast - the 1g floor binds
        // and the kinetic reserve is spent by the PN terminal dash instead. Pure PN on closing
        // aspects keeps the instantaneous cap untouched - the budget only bounds the bias.
        // A TVC type's boost-phase budget also excludes zero-lift drag: vectoring steers the
        // motor rather than paying the aerodynamic zero-lift penalty for the correction.
        var turnBudgetG = MissileKinematics.SustainedLoadFactor(m.Type, m.Speed, m.Pos.Z, m.Age, _sim.WeatherAt(m.Pos));
        var aCmd = GuidanceLaw.PnAcceleration(m.Vel, toTarget, dist, estVel, estAcc, turnBudgetG, lockEfficiency);

        var current = m.Vel.Normalized;
        // The direction the PN command pushes the velocity this tick. The turn is still
        // capped by the g limit below - the command can demand more authority than the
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
        // capped by ω_max*dt (a fast missile is less agile in degrees per second than a slow
        // one with the same airframe limit), which is what lets a hard-turning target
        // out-turn a low-g missile and beat it kinematically.
        var maxOmega = maxG * FlightModel.G / Math.Max(1.0, m.Speed);
        var t = Math.Min(1.0, maxOmega * dt / angle);
        var sinA = Math.Sin(angle);
        var direction = current * (Math.Sin((1 - t) * angle) / sinA) + wanted * (Math.Sin(t * angle) / sinA);

        // The guidance load factor: how hard the missile is turning, in g. Capped at the
        // type's limit (or the aero-g limit for the energy model) - when the whole
        // correction fits in one tick (t == 1) the raw angle/dt is a discretisation
        // artifact, not a sustained load.
        // (Guarded: the turn rate is a per-second quantity, undefined at dt = 0.)
        m.LoadFactor = dt > 0
            ? Math.Min(maxG, (t * angle / dt) * m.Speed / FlightModel.G)
            : 1.0;

        // The speed. T2.1: the energy model preserves the current speed - the energy is
        // integrated by MissileKinematics.StepSpeed (thrust - drag - gravity), which runs
        // after this in StepMissiles. The legacy constant-speed model resets to the design
        // speed each tick, with a small R6 bleed for the turn (a bounded stopgap for the
        // induced drag: a real rocket motor still has thrust, so the speed never collapses
        // to zero; a full-rate turn costs a few percent).
        var speed = hasEnergy
            ? m.Speed
            : m.Type.Speed / (1.0 + 0.0005 * Math.Max(0.0, m.LoadFactor - 1.0));
        m.Vel = direction * speed;
    }


}

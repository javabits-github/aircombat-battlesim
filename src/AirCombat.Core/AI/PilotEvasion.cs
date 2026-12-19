using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.AI;

/// <summary>
/// The pilot's evasion layer (B2: split out of <see cref="Pilot"/>, the
/// <see cref="PilotRadio"/> pattern). <i>How</i> the pilot defends itself once a threat is
/// on it: the inbound-missile evasion (<see cref="DoEvade"/> - maneuver selection for the
/// situation, the F-pole estimate from the MAW's picture, and the classic hard-break
/// fallback), and the head-on defense (<see cref="HeadOnAircraft"/> +
/// <see cref="DoThachWeave"/> - the element's collision-course response).
///
/// <para>The pilot owns one of these. It reads the pilot's live <see cref="Pilot.Aircraft"/>,
/// <see cref="Pilot.Squadron"/>, <see cref="Pilot.TargetId"/>, and
/// <see cref="Pilot.ActiveManeuver"/>, and drives the pilot's maneuver execution
/// (<see cref="Pilot.StartManeuver"/> / <see cref="Pilot.StepManeuver"/>) and the hard-break
/// control commands. The <i>tactics</i> stay in the pilot - the state machine decides <i>when</i>
/// to evade (the missile-inbound branch, the gated SAM break-away, the evade exit) and this
/// layer decides <i>how</i>. The SAM break-away itself is not here: it is a gated EW side
/// action wired to the reaction gate and the re-validation (see the pilot's SAM branch).</para>
///
/// <para>No RNG is used in this layer (the maneuver commands are a pure function of the
/// geometry), so it never shifts the sim's RNG sequence (the battle dynamics stay
/// deterministic). The N5 break scatter is the one thing that touches the battle's
/// randomness - and even it is drawn by the <see cref="Pilot"/> (once per inbound
/// missile) and passed in: this layer only <i>applies</i> it (the commit latency and
/// the rotated threat reference), staying a pure function of its inputs.</para>
/// </summary>
internal sealed class PilotEvasion
{
    private readonly Pilot _pilot;

    public PilotEvasion(Pilot pilot) => _pilot = pilot;

    // N5 lever 2: the per-engagement commit latch - the id of the missile whose break
    // scatter is running, and the remaining commit latency (s). A new missile re-arms
    // both (the pilot draws a fresh scatter for it); the same missile re-cued keeps its
    // latch (the engagement's scatter persists across a band exit and return).
    private int _commitThreatId = int.MinValue;
    private double _commitTimer;

    // The minimum (MAW-estimated) missile speed (m/s) at which the F-pole is reliable (T2.1c).
    // The MAW's velocity estimate converges to the true speed over a few ticks; a fresh fix
    // reads ~0, so below this threshold the MAW has not converged and the pilot falls back
    // to the usual (aspect/range/speed/altitude) evasion selection.
    private const double MinReliableMissileSpeed = 100.0;

    /// <summary>
    /// Evade an inbound missile with a combat maneuver. <paramref name="threatPos"/> is the
    /// MAW's *estimated* missile position (X10) - a bearing + rough range, not the missile's
    /// true position - so the evasion is honest and carries the MAW's error; N5 rotates it
    /// by the pilot's execution scatter on top. <paramref name="threat"/> is the true
    /// missile (read for its pitbull state, consistent with reading its seeker type for the
    /// radio call, and for the per-engagement commit latch). <paramref name="scatter"/> is
    /// the pilot's once-per-missile break scatter (N5 lever 2): its commit latency delays
    /// the maneuver's start (the general hard-break defense flies meanwhile) and its
    /// reference error rotates the aim. The pilot picks a defensive maneuver for the
    /// situation (see <see cref="SelectEvadeManeuver"/>) and runs it; if none is active it
    /// falls back to the classic hard break.
    /// </summary>
    internal void DoEvade(BattleSimulation sim, Vec3 threatPos, Missile? threat, BreakScatter scatter, double dt)
    {
        var a = _pilot.Aircraft;
        // The MAW's estimated missile velocity (honest sensing) feeds the BFM state's
        // lead angle and exit rules; zero when the MAW has not converged.
        var threatVel = sim.GetEwSuite(a.Id)?.InboundMissileVelocity ?? Vec3.Zero;

        // N5: a new engagement arms this missile's commit latency (the scatter itself was
        // drawn by the pilot - this layer stays RNG-free).
        if (threat is { } armed && _commitThreatId != armed.Id)
        {
            _commitThreatId = armed.Id;
            _commitTimer = scatter.CommitLatency;
        }

        // N5 lever 2: the execution error - the break is aimed at the threat reference
        // rotated by the scatter, so the flown aspect rides off the true line of sight by
        // that much (the notch holds its beam on the rotated reference; the missile then
        // sees residual closing instead of the starved beam). The rotated reference feeds
        // the maneuver selection, the BFM step, and the fallback break alike.
        threatPos = RotateForExecution(a, threatPos, scatter.ReferenceError);

        if (_commitTimer > 0)
        {
            // N5: committing - the pilot is evading but has not yet committed to the
            // maneuver; fly the general hard-break defense (the fallback below) until the
            // latency runs out, then the selection takes over on the next tick.
            _commitTimer -= dt;
        }
        else
        {
            if (_pilot.ActiveManeuver == ManeuverKind.None)
            {
                // A missile in pitbull mode (datalink lost) is committed to a fixed intercept
                // point - it cannot re-aim. The best defense is to turn away from that point:
                // a hard break the missile cannot follow (T2.1c).
                if (threat is { PitbullActive: true })
                {
                    _pilot.StartManeuver(ManeuverKind.Break, threatPos, 0, threatVel);
                }
                else
                {
                    // If a live mate is also evading, the element splits in opposite directions
                    // (coordinated defensive split) so the missile cannot cover both; otherwise
                    // pick the usual solo defensive maneuver for the situation.
                    var mateEvading = _pilot.Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
                        sim.GetPilot(m.Id) is { State: PilotState.Evade });
                    if (mateEvading)
                        _pilot.StartManeuver(ManeuverKind.DefensiveSplit, threatPos, _pilot.RoleSide(), threatVel);
                    else
                    {
                        // The F-pole (T2.1c): the MAW's estimated missile speed, and (if the MAW
                        // has converged) the missile's turn capability. The pilot uses this to
                        // decide whether a turning maneuver is effective (see SelectEvadeManeuver).
                        var mawSpeed = sim.GetEwSuite(a.Id)?.InboundMissileVelocity?.Length ?? 0.0;
                        double? missileTurnRate = null;
                        if (mawSpeed > MinReliableMissileSpeed && threat is { } t)
                        {
                            // T3.3: the field at the MAW's *estimated* threat position (honest:
                            // the pilot infers the weather where it thinks the missile is).
                            var aeroG = MissileKinematics.AeroG(t.Type, mawSpeed, t.Pos.Z, t.Age, sim.WeatherAt(threatPos));
                            missileTurnRate = Math.Min(t.Type.MaxTurnG, aeroG) * FlightModel.G / mawSpeed;
                        }
                        // T4.3(d): the threat's seeker type - the RWR threat library names the
                        // inbound missile (the same honest read the pitbull state and the radio
                        // call use), and it decides whether the notch is on the menu: a
                        // radar-guided seeker is defeated by flying its line of sight; an IR
                        // one is not (the notch is a radar-seeker countermeasure).
                        SelectEvadeManeuver(sim, threatPos, missileTurnRate, threatVel,
                            threat?.Type.IsRadarGuided == true);
                    }
                }
            }
            if (_pilot.ActiveManeuver != ManeuverKind.None && _pilot.StepManeuver(threatPos, threatVel, dt))
                return;
        }
        // Fallback: the classic hard break away from the threat. P2: the turn rides the
        // shaper's evade channel (the evade gain, deadband, damping, slew - the same
        // disease as the navigation path, the same laws); the power stays pinned (a break
        // is full power, full afterburner - there is no boundary to latch).
        var away = Vec3.HeadingOf(a.Pos - threatPos);
        var err = MathUtil.WrapAngle(away - a.Heading);
        _pilot.TurnCommand = _pilot.ShapedEvadeTurn(err, dt);
        _pilot.ClimbCommand = (a.Altitude > threatPos.Z ? -80 : 80) * (0.5 + a.Skill * 0.5);
        a.Throttle = 1.0;
        a.Afterburner = true;
    }

    /// <summary>
    /// Rotates the threat reference about the aircraft by the scatter's execution error
    /// (N5 lever 2): the horizontal range is preserved and the vertical offset rides along
    /// (the EW suite's MAW estimator projects the same way), the bearing shifts by
    /// <paramref name="errorRad"/>. Zero error is the identity - a top-skill pilot's break
    /// is aimed true. Internal for tests.
    /// </summary>
    internal static Vec3 RotateForExecution(Aircraft a, Vec3 threatPos, double errorRad)
    {
        if (errorRad == 0.0) return threatPos;
        var toThreat = threatPos - a.Pos;
        var horizontal = new Vec3(toThreat.X, toThreat.Y, 0);
        var hLen = horizontal.Length;
        if (hLen < 1e-6) return threatPos; // straight up/down: no bearing to rotate
        var rotated = Vec3.FromHeading(Vec3.HeadingOf(toThreat) + errorRad) * hLen;
        return a.Pos + new Vec3(rotated.X, rotated.Y, toThreat.Z);
    }

    /// <summary>
    /// The first enemy contact on a head-on collision course that is a *genuine* threat, or
    /// null. A contact qualifies if it is not our current target, is inside our guns
    /// envelope (&lt; 1500 m - close enough to actually guns-attack us, the same guns range
    /// the weapon envelope uses), is ahead of us (aspect &lt; 0.35 rad), and is closing
    /// fast (&gt; 200 m/s). Honest: uses the sensor contact (estimated position/velocity),
    /// not truth.
    ///
    /// <para>The guns-envelope range is deliberate: a Thach weave is a defense against a
    /// head-on *attack*, so it must only fire when the aircraft is an *imminent* guns threat,
    /// not one merely approaching at long range. (Firing at 2500 m made it trigger on every
    /// converging aircraft in a dense battle - 55% of all maneuvers - crowding out the
    /// offensive maneuvers and stalling the battle.)</para>
    /// </summary>
    internal Contact? HeadOnAircraft(BattleSimulation sim)
    {
        var a = _pilot.Aircraft;
        foreach (var c in a.Contacts)
        {
            if (c.TargetId == _pilot.TargetId) continue; // not our current target
            var e = sim.GetAircraft(c.TargetId);
            if (e is not { Alive: true } || e.Faction == a.Faction) continue;
            var toContact = c.EstimatedPosition - a.Pos;
            var dist = toContact.Length;
            if (dist >= 1_500) continue; // not in the guns envelope - not an imminent threat
            var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(toContact) - a.Heading));
            if (aspect >= 0.35) continue; // not head-on
            var closing = -Vec3.Dot(toContact.Normalized, c.EstimatedVelocity - a.Velocity);
            if (closing <= 200) continue; // not closing fast
            return c;
        }
        return null;
    }

    /// <summary>
    /// Run a Thach weave against a head-on aircraft: the leader (side +1) breaks hard away
    /// and climbs while the wingman (side -1) flies on to draw the attacker, then the
    /// element attacks from behind. Started once; stepped for its duration.
    /// </summary>
    internal void DoThachWeave(BattleSimulation sim, Contact contact, double dt)
    {
        var a = _pilot.Aircraft;
        if (_pilot.ActiveManeuver == ManeuverKind.None)
        {
            _pilot.StartManeuver(ManeuverKind.ThachWeave, contact.EstimatedPosition,
                _pilot.Squadron.RoleOf(a) == 0 ? 1 : -1, contact.EstimatedVelocity);
            sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} runs a Thach weave");
        }
        if (_pilot.ActiveManeuver != ManeuverKind.None && _pilot.StepManeuver(contact.EstimatedPosition, contact.EstimatedVelocity, dt))
            return;
        // The weave just completed; the caller returns, so no further action this tick.
    }

    /// <summary>
    /// Pick a defensive maneuver for the current evasion. The choice depends on the
    /// missile's aspect (behind / side / ahead), its range, and our speed and altitude:
    /// a lag-displacement roll if it is behind, a hard break if it is very close (a
    /// guns defense - break away and climb out - when we are low), a <b>notch</b> if it
    /// is radar-guided (T4.3(d): fly its line of sight perpendicular - the radar seeker's
    /// PN command dies with the closing speed), a speed-bleed (high yo-yo, pitchback, or
    /// scissors) if we are fast, a speed-gain (low yo-yo or unloaded extension) if we are
    /// slow (a wings-level turn when too low to dive), a split or scissors at mid range,
    /// else a defensive spiral to bleed energy. The F-pole override below still wins
    /// over the notch: a jet that cannot out-turn the missile escapes with energy instead
    /// - a hard break if it is fast (F2: the speed-gain dive is already at its goal there),
    /// a dive if it is slow. The climb-shed selections (F3) are gated on climb authority at
    /// the up-leg power setting: a jet that cannot hold a real climb falls through to the
    /// scissors family.
    /// </summary>
    private void SelectEvadeManeuver(BattleSimulation sim, Vec3 threatPos, double? missileTurnRate,
        Vec3? threatVel = null, bool radarGuided = false)
    {
        var a = _pilot.Aircraft;
        var dist = (a.Pos - threatPos).Length;
        var toThreat = Vec3.HeadingOf(threatPos - a.Pos);
        var aspect = Math.Abs(MathUtil.WrapAngle(toThreat - a.Heading));
        var onSide = aspect > Math.PI * 0.3; // the missile is on our side, not ahead

        var fast = a.Airspeed > a.Model.MaxSpeed * 0.7;
        var slow = a.Airspeed < a.Model.StallSpeed * 1.5;

        var maneuver =
            aspect > Math.PI * 0.6 ? ManeuverKind.LagDisplacementRoll :  // behind: roll to make it overshoot
            dist < 2_000 ? (a.Altitude < 3_000 ? ManeuverKind.GunsDefense : // very close + low: break away and climb out
                             ManeuverKind.Break) :                          // very close + high: hard break
            // T4.3(d): the notch - a radar-guided missile is defeated by flying its line
            // of sight perpendicular: the radial velocity its seeker sees collapses toward
            // zero, and the PN command (proportional to the closing speed, clamped at
            // zero - T4.3(a)) dies with it. The MAW only warns inside ~7 km, so every
            // evasion is already in the missile's terminal band; below 2 km the missile
            // is committed (the break above), and one behind has already been notched or
            // passed (the roll above). An IR missile gets no notch: a heat seeker is not
            // a Doppler seeker - the beam break and the energy maneuvers remain its counters.
            radarGuided ? ManeuverKind.Notch :
            fast ? (a.Altitude > 8_000 ? ManeuverKind.HighYoYoDefense :   // fast + high: climb to shed speed
                    a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // fast + low: wings-level turns
                    (onSide ? ManeuverKind.RollingScissors : ManeuverKind.Pitchback)) :
            slow ? (a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // slow + low: turn, don't dive into the ground
                    (dist < 5_000 ? ManeuverKind.LowYoYo :                // slow + close: dive, then pull up
                     ManeuverKind.UnloadedExtension)) :                     // slow + far: pure dive to gain speed
            dist < 5_000 ? (onSide ? ManeuverKind.Scissors : ManeuverKind.DefensiveSplit) :
            ManeuverKind.DefensiveSpiral;                                 // far: bleed energy

        // F3: the climb-shed selections are gated on climb authority at the up-leg power
        // setting (CanClimbShed): a jet below the floor flies a flat glide there, not a
        // climb - it bleeds the speed the maneuver exists to manage without gaining any
        // altitude - so the fast branch falls through to the scissors family (wings-level
        // turns: the same part-power bleed, no climb). High: the flat scissors (the chain's
        // no-climb fast option); mid: the rolling scissors (the band's other option - the
        // roll displaces the seeker's aspect).
        if ((maneuver is ManeuverKind.HighYoYoDefense or ManeuverKind.Pitchback) &&
            !_pilot.CanClimbShed(sim))
            maneuver = a.Altitude > 8_000 ? ManeuverKind.FlatScissors : ManeuverKind.RollingScissors;

        // F-pole (T2.1c): the missile's turn capability (the F-pole) is the boundary of how
        // hard it can turn. If the MAW has converged (a non-null turn rate) and the pilot
        // cannot out-turn the missile (its own turn authority is below the missile's), a
        // turning maneuver is futile - the missile will follow the pilot's turn. In that
        // case the pilot uses energy to escape instead: a dive to gain the speed to out-run
        // the missile (an unloaded extension if it is too low to yo-yo, a low yo-yo if not).
        // The turn rates share the same aero-g model (MissileKinematics.AeroG, in g), so
        // the comparison is honest: it fires for genuinely agile missiles (high ClMax*S/m
        // in dense air) and not for fast ones in thin air, whose turn is aero-limited.
        //
        // F2: the energy-gain choices are only meaningful for a jet that is actually slow -
        // a fast jet is already above the speed the dive exists to gain (the very threshold
        // the exit rule reads), so a LowYoYo/UnloadedExtension ends on its first check: the
        // 1.1 s flap cycle of a stub start, a tick of hard-break fallback, a re-start. A
        // fast jet that cannot out-turn the missile flies a hard break instead - its exit is
        // the geometric one (the reference swings 90 deg around the nose, or the range
        // opens), never stubbed.
        if (missileTurnRate is { } mtr && a.InstantaneousTurnRate <= mtr)
            maneuver = a.Airspeed > a.Model.StallSpeed * 1.5
                ? ManeuverKind.Break
                : a.Altitude < 3_000 ? ManeuverKind.UnloadedExtension : ManeuverKind.LowYoYo;

        _pilot.StartManeuver(maneuver, threatPos, 0, threatVel);
    }
}

/// <summary>
/// The per-engagement break scatter (N5 lever 2): one seeded draw per inbound missile
/// that makes the defender's break imperfect in the two ways the BVR trace (2026-12-18)
/// measured it missing - the committed defensive maneuver starts late, and it is aimed
/// off the true line of sight. Both terms scale by (1 - skill), so a top-skill pilot
/// draws nothing and breaks perfectly (the T3.1c reaction-variance precedent: zero
/// spread, no draw, deterministic). The draw lives in the <see cref="Pilot"/> (once per
/// missile, at the inbound warning); <see cref="PilotEvasion"/> applies it - this type
/// is the hand-off.
/// </summary>
/// <param name="CommitLatency">The delay (s) before the committed defensive maneuver
/// starts; while it runs the pilot flies the general hard-break defense (the fallback,
/// no committed maneuver). Uniform in [0, <see cref="Tuning.Evasion.BreakCommitLatencyMax"/>
/// x (1 - skill)].</param>
/// <param name="ReferenceError">The bearing (rad) the threat reference is rotated by -
/// the flown aspect rides off the true line of sight by this much. Uniform in
/// [-<see cref="Tuning.Evasion.BreakReferenceErrorMax"/>, +<see
/// cref="Tuning.Evasion.BreakReferenceErrorMax"/>] x (1 - skill).</param>
internal readonly record struct BreakScatter(double CommitLatency, double ReferenceError)
{
    /// <summary>The perfect break: no latency, no error (a top-skill pilot's).</summary>
    public static BreakScatter Perfect => new(0.0, 0.0);

    /// <summary>
    /// Draws the scatter from the battle RNG (<see cref="BattleSimulation.Rng"/>) - the
    /// determinism contract (same seed → same draws → same battle) with the T3.1c
    /// precedent's skill rule: at skill ≥ 1 the imperfection is zero and nothing is
    /// drawn (no RNG consumed).
    /// </summary>
    internal static BreakScatter Draw(BattleSimulation sim, double skill)
    {
        var imperfection = 1.0 - Math.Clamp(skill, 0.0, 1.0);
        if (imperfection <= 0.0) return Perfect; // top-skill: no scatter, no draw
        return new(
            sim.Rng.NextDouble() * Tuning.Evasion.BreakCommitLatencyMax * imperfection,
            (sim.Rng.NextDouble() * 2 - 1) * Tuning.Evasion.BreakReferenceErrorMax * imperfection);
    }
}
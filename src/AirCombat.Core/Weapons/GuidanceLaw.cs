using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile guidance law (T4.3(a)): <b>proportional navigation</b> - the command is a
/// lateral acceleration proportional to the line-of-sight rate, scaled by the closing
/// velocity (<c>a = N*V_c*λ̇</c>), with the LOS rate taken directly from the guidance
/// estimate's relative motion rather than an extrapolated intercept point. This is the law
/// real terminal seekers fly; it replaces the lead-point "proportional-navigation-ish"
/// steer (a constant-acceleration prediction over the time-to-go), and a high-crossing
/// shot's miss distance falls with it - PN nulls the line of sight (a collision-course
/// fly-out) instead of chasing a predicted point.
///
/// <para><b>The law.</b> With the LOS vector <c>r</c> (missile -> target estimate), the
/// relative velocity <c>v = v_target - v_missile</c>, and the closing speed
/// <c>V_c = -(v*r̂)</c> (positive when closing), the commanded acceleration is
/// <c>N*V_c*v⊥/|r|</c>, where <c>v⊥ = v - r̂(v*r̂)</c> is the relative velocity's component
/// perpendicular to the LOS. That is exactly <c>N*V_c*λ̇</c> in the engagement plane:
/// <c>v⊥/|r|</c> is the rate at which the LOS unit vector rotates (rad/s), so the command
/// turns the missile toward the LOS drift at N times the closing-scaled rate. A missile on
/// a collision course has <c>v⊥ = 0</c> and flies straight (the PN fixed point); the
/// seeker's Kalman track supplies <c>v</c> (its velocity estimate), and the CA acceleration
/// estimate stays part of the seeker model - it is no longer extrapolated into a lead point.</para>
///
/// <para><b>The closing-speed clamp, floored.</b> Textbook PN reverses its command when the
/// aspect stops closing (<c>V_c &lt; 0</c> - a target that has crossed behind and is pulling
/// away): the sign of the gain flips and the missile turns the wrong way. The law clamps
/// <c>V_c</c> at zero so the command never reverses - but a hard zero is an idealisation: a
/// real seeker's authority does not vanish at a beam aspect, it <i>degrades to a residual</i>
/// (the autopilot keeps a minimum turn ability while the LOS still drifts). The clamp is
/// therefore floored at <see cref="BeamAuthorityFloor"/> of the missile's own speed: a
/// non-closing aspect gets a reduced command in the drift direction (the overshoot recovery
/// and the residual beam authority) instead of none. This keeps the PN beam weakness that
/// notch/beam evasion (T4.3(d)) exploits honest - the authority on a beam aspect is
/// <i>reduced</i>, not restored (a held perfect break still defeats the missile) - while
/// removing the unphysical failure the hard clamp produced: a missile that overshot its
/// break flew straight past the target, aspect receding, command starved to zero, and
/// expired tens of kilometres away instead of dying in the engagement area.</para>
///
/// <para><b>The F2 completion.</b> The floored clamp keeps the beam weakness honest, but a
/// real seeker closes the remaining gap with <b>lead computation</b>: when the aspect stops
/// closing, it flies to the predicted intercept point rather than nulling a LOS rate that no
/// longer reflects a closing geometry. <see cref="PnAcceleration"/> therefore adds a
/// starved-weighted <b>lead bias</b> - zero on every closing aspect (the head-on/tail wins of
/// T4.3(a) are bit-identical), ramping in as the closing falls toward the beam - bounded by
/// the missile's <b>energy-aware turn budget</b>: the bias is a sustained commitment, and
/// induced drag scales with n^2, so it is capped at the sustained load factor (the thrust-drag
/// balance g, <see cref="MissileKinematics.SustainedLoadFactor"/>, the missile analogue of the
/// aircraft's sustained bank, T4.2c). A commitment the energy state cannot pay for bleeds the
/// missile out before it reaches the intercept; the PN terminal dash - a short burst paid from
/// the kinetic reserve - keeps the instantaneous aero-g cap and is untouched by the budget.</para>
///
/// <para><b>Pure and testable.</b> A static function of its inputs - no RNG, no state -
/// shared by every live <c>Steer</c> call site (the terminal seeker, the midcourse datalink,
/// and the pitbull). The launch gate's two-body mirror
/// (<see cref="MissileKinematics.Intercept"/>) still flies the coarser lead-point predictor
/// it was built on - a deliberate T4.3(a) boundary: the gate is a launch filter, not the
/// fly-out, and keeping it on the old law leaves the AI's fire decisions (and the whole
/// validation baseline) untouched while the live missile's fly-out gets the real law.</para>
/// </summary>
public static class GuidanceLaw
{
    /// <summary>
    /// The navigation constant N (dimensionless): the classic proportional-navigation gain,
    /// in the standard 3-5 range. N = 3 is the stability minimum (against autopilot lag);
    /// higher N converges faster on a maneuvering target but amplifies seeker noise and
    /// overshoots late. 4 balances the two - a mid-range, defensible choice for the modern
    /// AAMs and IR seekers the catalog fields.
    /// </summary>
    public const double NavigationGain = 4.0;

    /// <summary>
    /// The beam-authority floor (fraction of the missile's own speed): the residual closing
    /// speed the clamp degrades to at a non-closing aspect, standing in for the real seeker's
    /// residual turn authority while the LOS still drifts (see the class remarks). A stationary
    /// missile has no floor - authority scales with the missile's own speed, so a jet that has
    /// bled to a crawl keeps only the crawl's authority.
    /// </summary>
    public const double BeamAuthorityFloor = 0.05;

    /// <summary>
    /// The proportional-navigation command acceleration (m/s^2) for one guidance step:
    /// <c>N*V_c*v⊥/|r|</c> (see the class remarks for the law and the floored clamp),
    /// <b>completed</b> (F2) with a lead bias on a starved aspect. Zero on a collision course
    /// (the LOS not rotating); at a non-closing aspect the closing speed degrades to the
    /// <see cref="BeamAuthorityFloor"/> residual instead of vanishing - a reduced command in
    /// the drift direction, never a reversed one - and the lead bias turns that residual into
    /// a commitment onto the predicted intercept point.
    ///
    /// <para><b>The F2 lead bias.</b> Pure PN's gain scales with the closing speed, so on a
    /// beam aspect - the target crossing perpendicular, the range not shrinking - the command
    /// is starved to the floor residual and, on a <i>parallel</i> beam (the target drifting
    /// anti-parallel to the missile's own course), that residual points anti-parallel to the
    /// velocity: it produces no turn at all, and the missile flies straight past and expires.
    /// This is the honest PN beam weakness T4.3(d) models - but it is also a gap a real seeker
    /// closes with <b>lead computation</b>: when the aspect stops closing, the missile flies to
    /// the predicted intercept point rather than nulling a LOS rate that no longer reflects the
    /// closing geometry. The bias adds exactly that: a turn-toward-the-lead-point acceleration,
    /// weighted by how starved the aspect is (<see cref="Tuning.Guidance.LeadBlendClosing"/>)
    /// so it is <i>zero on every closing geometry</i> (head-on, tail chase keep pure PN - the
    /// T4.3(a) win is untouched) and ramps in only as the closing speed falls toward the beam.
    /// The lead point is the estimate extrapolated by a closing-floored time-to-go
    /// (<see cref="Tuning.Guidance.LeadClosingFloor"/>), plus the target's acceleration estimate
    /// near the fuze where the seeker's track supplies one. The bias refines - it does not
    /// erase - the notch weakness: a crossing beam against a faster missile converts (the
    /// physically correct outcome for an ARH with midcourse support), while an <i>outrunning</i>
    /// notch still defeats the missile (the commit is futile and it expires chasing).</para>
    /// </summary>
    /// <param name="missileVel">The missile's current velocity (m/s).</param>
    /// <param name="los">The LOS vector, missile -> target estimate (m).</param>
    /// <param name="dist">The LOS length (m) - the call sites floor it at 1.0.</param>
    /// <param name="targetVel">The target's estimated velocity (m/s) - the seeker track's
    /// velocity estimate, or zero for a fixed point (pitbull) / a stationary target.</param>
    /// <param name="targetAcc">The target's estimated acceleration (m/s^2) - the seeker track's
    /// CA estimate, used for the lead point's near-fuze extrapolation; zero for the midcourse
    /// datalink (which carries no acceleration) and the pitbull (a fixed point). Bounded by
    /// construction: it only multiplies a <i>small</i> near-fuze time-to-go, never the large
    /// midcourse one (where this is zero), so the noise-amplification T4.3(a) moved away from
    /// does not return.</param>
    /// <param name="sustainedLoadFactor">The energy-aware turn budget (g) - the largest load
    /// the missile's energy state can <i>sustain</i> (<see cref="MissileKinematics.SustainedLoadFactor"/>:
    /// the thrust-drag balance, the missile analogue of the aircraft's sustained bank, T4.2c).
    /// The lead bias is a <b>sustained</b> commitment, so its acceleration is capped at this
    /// load: induced drag scales with n^2, and a commitment flown past what the energy state
    /// can pay for bleeds the missile out before it reaches the intercept (F2's measured
    /// beam failure - a 90° commit at the aero limit cost 1372 -> 124 m/s). The PN command
    /// itself is untouched: the terminal dash is a short burst paid from the kinetic reserve,
    /// governed by the steer's instantaneous aero-g cap. The default (no budget) leaves the
    /// bias uncapped - the law's pure-math behavior; the live steer passes the missile's
    /// energy state.</param>
    /// <param name="lockEfficiency">Lever 3 (decision point 9): the seeker's lock efficiency
    /// (0-1, <see cref="SeekerLock.Efficiency"/>) - the fraction of the PN authority the seeker
    /// can actually command given the geometry. It scales the floored residual (the beam-authority
    /// floor) <i>and</i> the lead bias: a radar seeker notched on a held break (efficiency -> 0)
    /// has neither - its command starves and it flies straight past - while a locked seeker (1.0,
    /// the default) commands the full floored residual, bit-identical to the pre-lever-3 law. An IR
    /// seeker is notch-resistant and floors high (<see cref="Tuning.Guidance.IrLockFloor"/>), so the
    /// defender's beam break does not defeat it. Read on the true geometry at the live terminal-
    /// seeker call site; the midcourse datalink and the pitbull pass the default (the missile's own
    /// seeker is not tracking there).</param>
    public static Vec3 PnAcceleration(Vec3 missileVel, Vec3 los, double dist, Vec3 targetVel,
        Vec3 targetAcc = default, double sustainedLoadFactor = double.PositiveInfinity,
        double lockEfficiency = 1.0)
    {
        var rHat = los / dist;
        var vRel = targetVel - missileVel;
        var radial = Vec3.Dot(vRel, rHat);
        // The clamp, floored: authority degrades to a residual at a non-closing aspect
        // instead of vanishing - and never reverses (the command stays in the drift).
        // Lever 3 (decision point 9): the floor - and the lead bias below - scale with the
        // seeker's lock efficiency. A notched radar seeker (lockEfficiency -> 0) has no residual
        // authority and cannot compute a lead point; a locked seeker (1.0, the default) commands
        // the full floored residual, bit-identical to the pre-lever-3 law. A closing aspect is
        // untouched either way: the real closing (-radial) dominates the floor there.
        var speed = missileVel.Length;
        var floor = lockEfficiency * BeamAuthorityFloor * speed;
        var closing = Math.Max(floor, -radial);
        var vPerp = vRel - rHat * radial;     // the LOS-relative drift (the λ̇ direction)
        var aPn = vPerp * (NavigationGain * closing / dist);

        // F2: the lead bias - zero on a closing aspect, ramping in as the closing starves.
        // A stationary missile has no lead authority (it cannot fly to the lead point), so
        // the bias is skipped entirely; that also keeps the time-to-go finite (the floor
        // scales with the missile's own speed).
        if (speed < 1e-9) return aPn;
        var starved = MathUtil.Clamp(1.0 - closing / (Tuning.Guidance.LeadBlendClosing * speed), 0.0, 1.0);
        if (starved <= 0.0) return aPn; // a genuinely closing aspect keeps pure PN

        // The lead point: the estimate extrapolated to the (closing-floored) time-to-go, plus
        // the target's acceleration near the fuze. The floor keeps tGo finite on a beam.
        var tGo = dist / Math.Max(Tuning.Guidance.LeadClosingFloor * speed, closing);
        var leadOffset = los + targetVel * tGo + targetAcc * (tGo * tGo * 0.5);
        var leadLen = Math.Max(1.0, leadOffset.Length);
        var leadDir = leadOffset / leadLen;
        var curDir = missileVel / speed;
        // Turn-toward-the-lead-point: the acceleration that rotates the velocity onto the
        // lead direction, scaled by speed so the commanded turn *rate* is speed-independent.
        var aLead = (leadDir - curDir) * (speed * Tuning.Guidance.LeadGain);

        // F2: the energy-aware turn budget - the bias is a sustained commitment, bounded by
        // the load the energy state can pay for (see the parameter's remarks). The cap scales
        // the bias down, never reverses it; the PN residual rides on top untouched.
        // Lever 3 (decision point 9): the bias is also a *seeker* computation - a seeker that
        // has lost Doppler lock on a held notch cannot compute a lead point either - so the
        // commitment scales with the lock efficiency (1.0 = the default, bit-identical).
        var biasAcc = starved * lockEfficiency * aLead;
        if (sustainedLoadFactor < double.PositiveInfinity)
        {
            var nBias = biasAcc.Length / FlightModel.G;
            if (nBias > sustainedLoadFactor)
                biasAcc *= (sustainedLoadFactor * FlightModel.G) / biasAcc.Length;
        }
        return aPn + biasAcc;
    }
}
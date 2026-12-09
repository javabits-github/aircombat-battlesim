using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile guidance law (T4.3(a)): <b>proportional navigation</b> — the command is a
/// lateral acceleration proportional to the line-of-sight rate, scaled by the closing
/// velocity (<c>a = N·V_c·λ̇</c>), with the LOS rate taken directly from the guidance
/// estimate's relative motion rather than an extrapolated intercept point. This is the law
/// real terminal seekers fly; it replaces the lead-point "proportional-navigation-ish"
/// steer (a constant-acceleration prediction over the time-to-go), and a high-crossing
/// shot's miss distance falls with it — PN nulls the line of sight (a collision-course
/// fly-out) instead of chasing a predicted point.
///
/// <para><b>The law.</b> With the LOS vector <c>r</c> (missile → target estimate), the
/// relative velocity <c>v = v_target − v_missile</c>, and the closing speed
/// <c>V_c = −(v·r̂)</c> (positive when closing), the commanded acceleration is
/// <c>N·V_c·v⊥/|r|</c>, where <c>v⊥ = v − r̂(v·r̂)</c> is the relative velocity's component
/// perpendicular to the LOS. That is exactly <c>N·V_c·λ̇</c> in the engagement plane:
/// <c>v⊥/|r|</c> is the rate at which the LOS unit vector rotates (rad/s), so the command
/// turns the missile toward the LOS drift at N times the closing-scaled rate. A missile on
/// a collision course has <c>v⊥ = 0</c> and flies straight (the PN fixed point); the
/// seeker's Kalman track supplies <c>v</c> (its velocity estimate), and the CA acceleration
/// estimate stays part of the seeker model — it is no longer extrapolated into a lead point.</para>
///
/// <para><b>The closing-speed clamp, floored.</b> Textbook PN reverses its command when the
/// aspect stops closing (<c>V_c &lt; 0</c> — a target that has crossed behind and is pulling
/// away): the sign of the gain flips and the missile turns the wrong way. The law clamps
/// <c>V_c</c> at zero so the command never reverses — but a hard zero is an idealisation: a
/// real seeker's authority does not vanish at a beam aspect, it <i>degrades to a residual</i>
/// (the autopilot keeps a minimum turn ability while the LOS still drifts). The clamp is
/// therefore floored at <see cref="BeamAuthorityFloor"/> of the missile's own speed: a
/// non-closing aspect gets a reduced command in the drift direction (the overshoot recovery
/// and the residual beam authority) instead of none. This keeps the PN beam weakness that
/// notch/beam evasion (T4.3(d)) exploits honest — the authority on a beam aspect is
/// <i>reduced</i>, not restored (a held perfect break still defeats the missile) — while
/// removing the unphysical failure the hard clamp produced: a missile that overshot its
/// break flew straight past the target, aspect receding, command starved to zero, and
/// expired tens of kilometres away instead of dying in the engagement area.</para>
///
/// <para><b>Pure and testable.</b> A static function of its inputs — no RNG, no state —
/// shared by every live <c>Steer</c> call site (the terminal seeker, the midcourse datalink,
/// and the pitbull). The launch gate's two-body mirror
/// (<see cref="MissileKinematics.Intercept"/>) still flies the coarser lead-point predictor
/// it was built on — a deliberate T4.3(a) boundary: the gate is a launch filter, not the
/// fly-out, and keeping it on the old law leaves the AI's fire decisions (and the whole
/// validation baseline) untouched while the live missile's fly-out gets the real law.</para>
/// </summary>
public static class GuidanceLaw
{
    /// <summary>
    /// The navigation constant N (dimensionless): the classic proportional-navigation gain,
    /// in the standard 3–5 range. N = 3 is the stability minimum (against autopilot lag);
    /// higher N converges faster on a maneuvering target but amplifies seeker noise and
    /// overshoots late. 4 balances the two — a mid-range, defensible choice for the modern
    /// AAMs and IR seekers the catalog fields.
    /// </summary>
    public const double NavigationGain = 4.0;

    /// <summary>
    /// The beam-authority floor (fraction of the missile's own speed): the residual closing
    /// speed the clamp degrades to at a non-closing aspect, standing in for the real seeker's
    /// residual turn authority while the LOS still drifts (see the class remarks). A stationary
    /// missile has no floor — authority scales with the missile's own speed, so a jet that has
    /// bled to a crawl keeps only the crawl's authority.
    /// </summary>
    public const double BeamAuthorityFloor = 0.05;

    /// <summary>
    /// The proportional-navigation command acceleration (m/s²) for one guidance step:
    /// <c>N·V_c·v⊥/|r|</c> (see the class remarks for the law and the floored clamp). Zero on
    /// a collision course (the LOS not rotating); at a non-closing aspect the closing speed
    /// degrades to the <see cref="BeamAuthorityFloor"/> residual instead of vanishing — a
    /// reduced command in the drift direction, never a reversed one.
    /// </summary>
    /// <param name="missileVel">The missile's current velocity (m/s).</param>
    /// <param name="los">The LOS vector, missile → target estimate (m).</param>
    /// <param name="dist">The LOS length (m) — the call sites floor it at 1.0.</param>
    /// <param name="targetVel">The target's estimated velocity (m/s) — the seeker track's
    /// velocity estimate, or zero for a fixed point (pitbull) / a stationary target.</param>
    public static Vec3 PnAcceleration(Vec3 missileVel, Vec3 los, double dist, Vec3 targetVel)
    {
        var rHat = los / dist;
        var vRel = targetVel - missileVel;
        var radial = Vec3.Dot(vRel, rHat);
        // The clamp, floored: authority degrades to a residual at a non-closing aspect
        // instead of vanishing — and never reverses (the command stays in the drift).
        var floor = BeamAuthorityFloor * missileVel.Length;
        var closing = Math.Max(floor, -radial);
        var vPerp = vRel - rHat * radial;     // the LOS-relative drift (the λ̇ direction)
        return vPerp * (NavigationGain * closing / dist);
    }
}
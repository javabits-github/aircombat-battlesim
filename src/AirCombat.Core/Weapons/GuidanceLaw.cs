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
/// <para><b>The closing-speed clamp.</b> Textbook PN reverses its command when the aspect
/// stops closing (<c>V_c &lt; 0</c> — a target that has crossed behind and is pulling
/// away): the sign of the gain flips and the missile turns the wrong way. A real seeker's
/// authority simply vanishes in that geometry instead — the law clamps <c>V_c</c> at zero,
/// so a non-closing aspect gets no command (the missile flies straight on its current
/// course). This is the PN beam weakness that notch/beam evasion (T4.3(d)) exploits,
/// modelled honestly rather than papered over.</para>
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
    /// The proportional-navigation command acceleration (m/s²) for one guidance step:
    /// <c>N·V_c·v⊥/|r|</c> (see the class remarks for the law and the clamp). Zero on a
    /// collision course (the LOS not rotating) and at a non-closing aspect (the clamp).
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
        var closing = Math.Max(0.0, -radial); // the clamp: authority vanishes, never reverses
        var vPerp = vRel - rHat * radial;     // the LOS-relative drift (the λ̇ direction)
        return vPerp * (NavigationGain * closing / dist);
    }
}
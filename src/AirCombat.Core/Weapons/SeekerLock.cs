using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Lever 3 (decision point 9): the seeker's <b>lock efficiency</b> - the fraction of the
/// proportional-navigation authority a seeker can actually command given the engagement
/// geometry. N5's diagnosis separated what the model had conflated: the ~3 g beam figure is
/// <i>guidance</i> starvation, not airframe authority (the airframe channel - the catalog's
/// <c>maxTurnG</c>, <see cref="MissileAero.AeroG"/>'s dynamic-pressure scaling, and
/// <see cref="MissileGuidance"/>'s <c>min(MaxTurnG, AeroG)</c> cap - is already honest and
/// aspect-independent). The ~3 g came from <see cref="GuidanceLaw.BeamAuthorityFloor"/>'s
/// uniform 5% residual starving the PN gain <c>N*V_c*λ̇</c> on a held break - a stand-in for
/// the real notch mechanism, which is <b>seeker lock loss</b>: a Doppler seeker discriminates
/// the target on its range rate, and when the defender holds a break the radial velocity falls
/// into the clutter notch and the track drops. This model replaces the uniform floor with a
/// lock efficiency that depends on the geometry <i>and</i> the seeker type, so the outcome
/// falls out physically: a perfect notch starves a radar missile's command (the right outcome,
/// the right mechanism); a scattered notch (N5's ±15° reference error ≈ 250 m/s residual)
/// holds lock and the PN works.
///
/// <para><b>The geometry it reads.</b> The lock efficiency is a function of the <b>radial
/// velocity</b> - the target's range rate, <c>(v_target - v_missile)·r̂</c> - whose magnitude is
/// the Doppler shift the seeker measures. It is read on the <b>true</b> engagement geometry,
/// the same basis as the F1 gimbal (<see cref="WeaponsGeometry.SeekerInGimbal"/>): the lock is
/// a <i>capability limit</i> of the seeker set by the actual kinematics, not a sensor estimate
/// (the seeker's Doppler gate acts on the real return's range rate, and the defender's notch is
/// a kinematic fact). That keeps it deterministic - no feedback through the noisy Kalman track -
/// and it is the range-gate's <i>estimate</i> basis (the acquisition story) that stays on the
/// estimate; this is the capability story. The magnitude (<c>|radial|</c>) is what the Doppler
/// gate sees, matching the ground radar's MTI notch, which bands on <c>|radial|</c> too
/// (<see cref="Sensors.RadarPhysics.NotchWidth"/>).</para>
///
/// <para><b>Seeker type.</b> A <b>radar</b> seeker (ARH/SARH) has a Doppler gate: on a held
/// perfect notch the range rate collapses toward zero, the gate loses the target, and lock
/// efficiency ramps to <b>0</b> - the PN command starves with it (the hard notch). An <b>IR</b>
/// seeker has no Doppler gate: it is notch-resistant, degrading only gently with the target's
/// aspect (less plume seen broadside) to a residual <see cref="Tuning.Guidance.IrLockFloor"/> -
/// the defender's beam break does not defeat it (the T4.3(d) anchor: a defender does not notch a
/// heat seeker). A closing geometry (head-on, tail chase) has a large range rate, so lock holds
/// at 1 and the law's closing-aspect behavior is untouched.</para>
///
/// <para><b>Pure and testable.</b> A static function of its inputs - no RNG, no state - so it
/// keeps the simulation deterministic. The live fly-out reads it on the true geometry at the
/// terminal-seeker call site; the launch gate's two-body mirror does not (the gate is a launch
/// filter and never models the post-launch notch counter-maneuver - the deliberate T4.3(a)
/// boundary, as for the PN law itself).</para>
/// </summary>
internal static class SeekerLock
{
    /// <summary>
    /// The lock efficiency (fraction of the PN authority, 0-1) a seeker can command at the given
    /// radial velocity (the target's range rate, m/s - signed; the magnitude is what the Doppler
    /// gate measures). A <b>radar</b> seeker's efficiency ramps linearly from 1 at
    /// <c>|radial| >= <see cref="Tuning.Guidance.NotchClosing"/></c> down to <b>0</b> at
    /// <c>|radial| = 0</c> - the hard Doppler notch: a held perfect break collapses the lock. An
    /// <b>IR</b> seeker shares the ramp but bottoms out at <see cref="Tuning.Guidance.IrLockFloor"/>
    /// - the gentle beam degradation of a notch-resistant heat seeker. A degenerate (zero) radial
    /// velocity is the beam aspect itself: the radar floor (0) or the IR floor.
    /// </summary>
    /// <param name="radarGuided">Whether the seeker is radar-guided (the Doppler notch applies);
    /// false for an IR seeker (notch-resistant, floors at <see cref="Tuning.Guidance.IrLockFloor"/>).</param>
    /// <param name="radialVelocity">The target's radial velocity (range rate), m/s, signed - the
    /// component of <c>v_target - v_missile</c> along the line of sight. Only its magnitude
    /// matters (the Doppler shift), so a closing and a receding geometry at the same range rate
    /// lock identically.</param>
    /// <returns>The lock efficiency in [0, 1]: 1 = full lock (the PN gain commands in full),
    /// 0 = lock lost (a notched radar seeker - the command starves).</returns>
    internal static double Efficiency(bool radarGuided, double radialVelocity)
    {
        // The ramp scale: |radial| relative to the notch closing. At or above the closing the
        // seeker holds full lock; below it the efficiency degrades toward the seeker's floor.
        var scale = Math.Abs(radialVelocity) / Tuning.Guidance.NotchClosing;
        return radarGuided
            ? MathUtil.Clamp(scale, 0.0, 1.0)                                  // radar: hard notch (floor 0)
            : MathUtil.Clamp(scale, Tuning.Guidance.IrLockFloor, 1.0);         // IR: gentle (floor IrLockFloor)
    }
}
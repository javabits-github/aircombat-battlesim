using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.3(a): the proportional-navigation law in isolation (<see cref="GuidanceLaw"/>) - the
/// pure math the live <c>Steer</c> calls. These test the law's physics directly (no sim, no
/// RNG): the collision-course fixed point, the closing-speed clamp and its beam-authority
/// floor (the honest PN beam weakness T4.3(d) exploits - reduced authority on a beam aspect,
/// never a reversed command and never a hard zero for a moving missile), the
/// <c>N*V_c*λ̇</c> magnitude and lateral direction, and the law's linearity in the closing
/// speed and the LOS rate. F2 completes the law: the starved-weighted lead bias and its
/// energy-aware turn budget are pinned alongside - including the invariance the anchors ride
/// on (a closing aspect keeps pure PN, bit-identical, with or without the budget).
/// </summary>
public class GuidanceLawTests
{
    /// <summary>
    /// A collision course is the PN fixed point: the relative velocity lies along the LOS,
    /// so the LOS is not rotating (<c>v⊥ = 0</c>) and the law commands nothing - the missile
    /// flies straight and stays on the collision course. A head-on geometry (missile and
    /// target closing along the same line) is the cleanest case.
    /// </summary>
    [Fact]
    public void CollisionCourse_Commands_Nothing()
    {
        // The missile flies east at 500 m/s at a target 4 km dead ahead closing at 200 m/s:
        // a head-on collision course. The relative velocity is purely along the LOS, so the
        // LOS rate is zero and PN commands no acceleration (the missile needs no turn).
        var missileVel = new Vec3(500, 0, 0);
        var los = new Vec3(4_000, 0, 0);
        var targetVel = new Vec3(-200, 0, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.Length, 9); // the fixed point: no command
    }

    /// <summary>
    /// The same fixed point against a stationary target directly ahead (the pitbull's fixed
    /// point / a sitting target): the missile is already aimed at it, the LOS is not rotating,
    /// so the law commands nothing.
    /// </summary>
    [Fact]
    public void StationaryTargetOnTheNose_Commands_Nothing()
    {
        var missileVel = new Vec3(300, 0, 0);
        var los = new Vec3(3_000, 0, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, Vec3.Zero);

        Assert.Equal(0.0, cmd.Length, 9);
    }

    /// <summary>
    /// The closing-speed clamp: at a <b>non-closing</b> aspect the command vanishes instead of
    /// reversing. Textbook PN flips the sign of the gain when <c>V_c &lt; 0</c> (a target that
    /// has crossed behind and is pulling away), turning the missile the <i>wrong</i> way; the
    /// law clamps <c>V_c</c> at zero, so the missile flies straight on its current course. This
    /// is the PN beam weakness the defender's notch/beam evasion (T4.3(d)) exploits - modelled
    /// honestly. The geometry here is a target receding along the LOS <i>and</i> drifting
    /// tangentially: without the clamp the command would reverse (point south); with it, zero.
    /// </summary>
    [Fact]
    public void NonClosingAspect_Commands_Nothing_Not_A_Reversed_Command()
    {
        // The missile is stationary; the target 1 km ahead recedes east at 100 m/s and drifts
        // north at 50 m/s. The radial (LOS) relative motion is positive (receding), so the
        // closing speed clamps to zero and the command is zero - not the reversed command a
        // textbook PN gain would produce.
        var missileVel = Vec3.Zero;
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(100, 50, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.Length, 9); // clamped to zero, never reversed
    }

    /// <summary>
    /// The law's core: an off-axis closing geometry commands <c>N*V_c*λ̇</c> - lateral
    /// (perpendicular to the LOS), in the direction the LOS is drifting, scaled by the closing
    /// speed. The missile flies east+closing while drifting south of the LOS; the stationary
    /// target therefore drifts north in the LOS, and PN turns the missile north to null it.
    /// </summary>
    [Fact]
    public void OffAxisClosing_Commands_N_Vc_LambdaDot_Laterally()
    {
        // Missile 1 km from a stationary target dead east, flying east at 300 m/s (closing)
        // and south at 200 m/s (off-axis). The LOS drifts north at λ̇ = v⊥/|r| = 200/1000 =
        // 0.2 rad/s; the closing speed is V_c = 300 m/s. The command is N*V_c*λ̇ =
        // 4 * 300 * 0.2 = 240 m/s^2, directed north (perpendicular to the LOS, turning the
        // missile back onto the drifting LOS).
        var missileVel = new Vec3(300, -200, 0);
        var los = new Vec3(1_000, 0, 0);
        var targetVel = Vec3.Zero;

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.X, 6);        // no component along the LOS (purely lateral)
        Assert.Equal(240.0, cmd.Y, 6);      // N*V_c*λ̇ = 4 * 300 * 0.2, north
        Assert.Equal(0.0, cmd.Z, 6);
        Assert.Equal(240.0, cmd.Length, 6);
        // Perpendicular to the LOS (a PN command is always lateral).
        Assert.Equal(0.0, Vec3.Dot(cmd, los / los.Length), 9);
    }

    /// <summary>
    /// The law is linear in the closing speed: doubling <c>V_c</c> doubles the command (the
    /// navigation gain <c>N</c> is the constant of proportionality).
    /// </summary>
    [Fact]
    public void Command_Doubles_With_Closing_Speed()
    {
        var los = new Vec3(1_000, 0, 0);
        var targetVel = Vec3.Zero;

        var slow = GuidanceLaw.PnAcceleration(new Vec3(300, -200, 0), los, los.Length, targetVel);
        var fast = GuidanceLaw.PnAcceleration(new Vec3(600, -200, 0), los, los.Length, targetVel);

        Assert.Equal(2 * slow.Y, fast.Y, 6); // V_c doubled (300 -> 600), command doubled
    }

    /// <summary>
    /// The law is linear in the LOS rate: doubling the off-axis (tangential) relative motion -
    /// hence <c>λ̇</c> - doubles the command.
    /// </summary>
    [Fact]
    public void Command_Doubles_With_LosRate()
    {
        var los = new Vec3(1_000, 0, 0);
        var targetVel = Vec3.Zero;

        var slow = GuidanceLaw.PnAcceleration(new Vec3(300, -200, 0), los, los.Length, targetVel);
        var fast = GuidanceLaw.PnAcceleration(new Vec3(300, -400, 0), los, los.Length, targetVel);

        Assert.Equal(2 * slow.Y, fast.Y, 6); // λ̇ doubled (v⊥ 200 -> 400), command doubled
    }

    /// <summary>
    /// The beam-authority floor: at a non-closing aspect with the missile still flying, the
    /// command degrades to a reduced residual in the drift direction instead of vanishing.
    /// This is the overshoot recovery - a missile that has flown past a breaking target keeps
    /// a residual turn authority (the real seeker's autopilot does not go limp on a beam
    /// aspect) instead of flying straight past and expiring kilometres away. The residual is
    /// <c>N*(floor*|v_missile|)*λ̇</c> - small: the notch weakness stays honest (a held
    /// perfect break still defeats the missile), it is no longer a hard zero.
    ///
    /// <para>F2: the starved aspect (closing 50 &lt; 1/2*1000) also activates the lead bias -
    /// the missile commits toward the lead point a second out (the outrunning target's
    /// position plus its velocity), adding ~5 m/s^2 of northward commitment and a small
    /// retrograde component (turning toward an off-axis point costs a little speed along the
    /// course) on top of the residual. The command stays small and in the drift direction:
    /// the completion refines the notch weakness, it does not erase it.</para>
    /// </summary>
    [Fact]
    public void NonClosingAspect_MovingMissile_Commands_Floored_Residual_Not_Zero()
    {
        // The missile flies east at 1000 m/s; the target 1 km ahead recedes east at 1200 m/s
        // (outrunning it along the LOS) and drifts north at 50 m/s. The radial relative motion
        // is +200 m/s (receding), so the clamp floors the closing speed at
        // 0.05 * 1000 = 50 m/s; the PN residual is N * 50 * (50/1000) = 10 m/s^2 north. F2's
        // lead bias (starved = 0.9) adds ~5.1 m/s^2 north + a -0.06 m/s^2 retrograde component
        // - the commitment onto the lead point (2200 m east, 50 m north, one second out).
        var missileVel = new Vec3(1000, 0, 0);
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(1_200, 50, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(-0.058, cmd.X, 3);       // the retrograde cost of turning onto the lead point
        Assert.Equal(15.112, cmd.Y, 3);       // the floored residual (10) + the lead commitment (~5.1), north
        Assert.Equal(0.0, cmd.Z, 6);
        Assert.True(cmd.Y > 0, "the command stays in the drift direction — never reversed");
    }

    /// <summary>
    /// The floor is the missile's own residual authority, not a licence to out-track the
    /// defender: at the same drift and range, the floored residual command is a small fraction
    /// of the closing-scaled command the same geometry produces while closing. The beam
    /// weakness T4.3(d) exploits is reduced, not restored - a held perfect break still beats
    /// the missile.
    /// </summary>
    [Fact]
    public void BeamAuthority_Residual_Is_A_Small_Fraction_Of_Closing_Command()
    {
        var los = new Vec3(1_000, 0, 0);
        var missileVel = new Vec3(1_000, 0, 0);

        // Same drift (50 m/s north), two aspects: the receding target (outrunning the missile
        // along the LOS - floored residual) vs a head-on closing target (west at 800 m/s into
        // the missile's east at 1000 - V_c = 1800, full closing-scaled command).
        var receding = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, new Vec3(1_200, 50, 0));
        var closing = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, new Vec3(-800, 50, 0));

        // The receding aspect is starved (closing 50 < 1/2*1000): the floored residual (10)
        // plus F2's lead commitment (~5.1) - still a small fraction of the closing command.
        // The closing aspect keeps pure PN (starved = 0) - the budget never touches it.
        Assert.Equal(15.112, receding.Y, 3);               // 4 * (0.05*1000) * 0.05 + the bias
        Assert.Equal(360.0, closing.Y, 6);                 // 4 * 1800 * 0.05
        Assert.True(receding.Length < 0.05 * closing.Length,
            "the beam residual must stay a small fraction of the closing command — the notch weakness");
    }

    // --- F2: the lead bias and its energy budget -----------------------------------

    /// <summary>
    /// F2 - the safety property the head-on/tail anchors ride on: on a genuinely closing
    /// aspect the lead bias is zero and the command is pure PN, bit-identical with or
    /// without the energy budget. The bias activates only when the aspect stops closing
    /// (closing &lt; 1/2*v_missile), so the T4.3(a) win on closing geometries is untouched -
    /// this pins that invariance for the off-axis closing geometry.
    /// </summary>
    [Fact]
    public void ClosingAspect_LeadBias_Is_Zero_Pure_PN_Regardless_Of_Budget()
    {
        // The T4.3(a) off-axis geometry: the missile closes at 300 m/s, well above
        // 1/2*|v| ~ 180 - starved = 0, pure PN, and the budget never touches it.
        var los = new Vec3(1_000, 0, 0);
        var missileVel = new Vec3(300, -200, 0);
        var targetVel = Vec3.Zero;

        var noBudget = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);
        var withBudget = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, default, 5.0);

        // N*V_c*λ̇ = 4 * 300 * 0.2 = 240 m/s^2 north (the T4.3(a) test's expected command).
        Assert.Equal(0.0, noBudget.X, 9);
        Assert.Equal(240.0, noBudget.Y, 9);
        Assert.Equal(0.0, noBudget.Z, 9);
        Assert.Equal(0.0, withBudget.X, 9);
        Assert.Equal(240.0, withBudget.Y, 9);
        Assert.Equal(0.0, withBudget.Z, 9);
    }

    /// <summary>
    /// F2 - the tail-chase invariance: a missile chasing a slower target along the LOS is a
    /// closing aspect (closing = v_missile - v_target &gt; 1/2*v_missile for any target slower
    /// than the missile), so the lead bias stays zero - the tail anchors are untouched.
    /// </summary>
    [Fact]
    public void TailChase_LeadBias_Is_Zero()
    {
        // A 1372 m/s missile chasing a 250 m/s target 10 km ahead on the same course:
        // closing = 1122 > 1/2*1372 = 686 -> starved = 0 -> pure PN; the geometry is a
        // collision course (no LOS drift), so the command is zero exactly as in T4.3(a).
        var los = new Vec3(0, 10_000, 0);
        var missileVel = new Vec3(0, 1_372, 0);
        var targetVel = new Vec3(0, 250, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, default, 5.0);

        Assert.Equal(0.0, cmd.Length, 9);
    }

    /// <summary>
    /// F2 - the beam completion itself: on a parallel beam (the geometry the pure-PN law
    /// flew straight past - the floored residual points anti-parallel to the velocity, so
    /// it turns nothing) the starved aspect activates the lead bias: the missile turns
    /// toward the lead point instead of expiring. The command is the starved-weighted
    /// turn-toward-the-lead-point - east (toward the beam) and slightly retrograde (the
    /// cost of turning) - magnitude <c>starved*|leadDir - curDir|*v*LeadGain</c>.
    /// </summary>
    [Fact]
    public void ParallelBeam_LeadBias_Turns_Toward_The_Lead_Point()
    {
        // The missile flies north at 1000 m/s; the target is 5 km east on the same course
        // (a parallel beam - zero relative velocity, closing at the 5% floor). The lead
        // point tGo = dist/v = 5 s out is (5000, 5000): the bias turns the missile toward
        // it - the turn a starved PN residual alone can never produce on a parallel beam.
        var los = new Vec3(5_000, 0, 0);
        var missileVel = new Vec3(0, 1_000, 0);
        var targetVel = new Vec3(0, 1_000, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.True(cmd.X > 0, "the parallel-beam missile must turn toward the beam (east), not fly straight past");
        Assert.True(cmd.Y < 0, "turning onto the lead point costs a little speed along the course (retrograde)");
        Assert.Equal(0.0, cmd.Z, 9);
        // starved = 1 - 50/500 = 0.9; leadDir = (√1/2, √1/2, 0); |leadDir - curDir| = 0.7654;
        // magnitude = 0.9 * 0.7654 * 1000 * 0.25 = 172.2 m/s^2.
        Assert.Equal(172.2, cmd.Length, 1);
    }

    /// <summary>
    /// F2 - the energy-aware turn budget: the lead bias is a sustained commitment, so its
    /// acceleration is capped at the sustained load factor (the thrust-drag balance g,
    /// <see cref="MissileKinematics.SustainedLoadFactor"/>). A 5 g budget caps the 172 m/s^2
    /// (~17.5 g) parallel-beam bias to exactly 5*g_0 - the commitment's direction is
    /// preserved, its affordability enforced. The default (no budget) leaves it uncapped.
    /// </summary>
    [Fact]
    public void Energy_Budget_Caps_The_Lead_Commitment()
    {
        var los = new Vec3(5_000, 0, 0);
        var missileVel = new Vec3(0, 1_000, 0);
        var targetVel = new Vec3(0, 1_000, 0);

        var capped = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, default, 5.0);
        var uncapped = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(5.0 * FlightModel.G, capped.Length, 6);  // the cap binds exactly
        Assert.True(capped.Length < uncapped.Length, "the 5 g budget must bind the 17.5 g bias");
        // The direction is preserved - the cap scales the commitment, never redirects it.
        Assert.Equal(uncapped.X / uncapped.Length, capped.X / capped.Length, 9);
        Assert.Equal(uncapped.Y / uncapped.Length, capped.Y / capped.Length, 9);
    }

    /// <summary>
    /// F2 - the near-fuze extrapolation: the seeker track's CA acceleration estimate feeds
    /// the lead point (<c>acc*tGo^2/2</c>), so a target pulling g near the fuze shifts the
    /// commitment onto where it is actually going. The term is bounded by construction - it
    /// only multiplies a <i>small</i> near-fuze time-to-go (the midcourse estimate carries no
    /// acceleration) - so the noise amplification T4.3(a) moved away from does not return.
    /// </summary>
    [Fact]
    public void Target_Acceleration_Shifts_The_Near_Fuze_Lead_Point()
    {
        // The parallel-beam geometry at 500 m (tGo = 0.5 s): without an acceleration estimate
        // the commitment is planar; with the target pulling up (Z), the lead point - and the
        // commitment - tilt toward the pull.
        var los = new Vec3(500, 0, 0);
        var missileVel = new Vec3(0, 1_000, 0);
        var targetVel = new Vec3(0, 1_000, 0);

        var noAcc = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);
        var withAcc = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, new Vec3(0, 0, 98));

        Assert.Equal(0.0, noAcc.Z, 9);
        Assert.True(withAcc.Z > 0, "the CA estimate must tilt the commitment toward the target's pull");
    }

    /// <summary>
    /// A stationary missile has no floor: authority scales with the missile's own speed, so a
    /// jet (or a missile) that has bled to a standstill commands nothing at a non-closing
    /// aspect - the residual is a property of the airframe's speed, not a free turn authority.
    /// </summary>
    [Fact]
    public void StationaryMissile_NonClosing_Still_Commands_Nothing()
    {
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(1_200, 50, 0); // receding + drifting

        var cmd = GuidanceLaw.PnAcceleration(Vec3.Zero, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.Length, 9); // floor = 0.05 * 0 = 0: no authority, no command
    }

    /// <summary>
    /// The navigation constant is the classic mid-range gain (4), in the standard 3-5 band:
    /// N = 3 is the stability minimum, higher N converges faster but amplifies seeker noise.
    /// </summary>
    [Fact]
    public void NavigationGain_Is_The_Classic_MidRange_Value()
    {
        Assert.Equal(4.0, GuidanceLaw.NavigationGain, 9);
        Assert.InRange(GuidanceLaw.NavigationGain, 3.0, 5.0);
    }

    // --- Lever 3 (decision point 9): the seeker-lock gating -------------------------------

    /// <summary>
    /// Lever 3 - the safety property the closing anchors ride on: on a genuinely closing aspect
    /// the real closing speed dominates the floor, so the lock model never binds and the command
    /// is pure PN, identical at any lock efficiency. The head-on/tail wins of T4.3(a) are
    /// untouched by the notch mechanism (a closing seeker holds full lock).
    /// </summary>
    [Fact]
    public void ClosingAspect_Is_Unaffected_By_Lock_Efficiency()
    {
        // The T4.3(a) off-axis closing geometry: closing 300 m/s is far above the notch, so the
        // floored residual never binds - the command is N*V_c*λ̇ = 240 m/s^2 north at any lock.
        var los = new Vec3(1_000, 0, 0);
        var missileVel = new Vec3(300, -200, 0);
        var targetVel = Vec3.Zero;

        var noLock = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, lockEfficiency: 0.0);
        var fullLock = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, lockEfficiency: 1.0);

        Assert.Equal(0.0, noLock.X, 9);
        Assert.Equal(240.0, noLock.Y, 9);
        Assert.Equal(fullLock.Y, noLock.Y, 9); // identical - a closing aspect is untouched by the lock
        Assert.Equal(0.0, noLock.Z, 9);
    }

    /// <summary>
    /// Lever 3 - the notch mechanism itself: on a held perfect break (the parallel beam, the range
    /// rate collapsed to zero) a seeker that has lost lock (efficiency 0) keeps neither the PN
    /// residual nor the lead bias - the command is zero and the missile flies straight past. This
    /// is the right outcome (the notch defeats the missile) for the right mechanism (lock loss),
    /// replacing the uniform floor's residual.
    /// </summary>
    [Fact]
    public void Zero_Lock_Starves_A_Notched_Aspect_To_Zero()
    {
        // The parallel beam: the target's velocity matches the missile's (zero relative motion),
        // the range rate is zero - a held perfect notch. Against a notched seeker (efficiency 0)
        // the floored residual and the lead bias both vanish.
        var los = new Vec3(5_000, 0, 0);
        var missileVel = new Vec3(0, 1_000, 0);
        var targetVel = new Vec3(0, 1_000, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, lockEfficiency: 0.0);

        Assert.Equal(0.0, cmd.Length, 9);
    }

    /// <summary>
    /// Lever 3 - partial lock degrades the notched command smoothly: between the starved zero and
    /// the full-lock commitment, a partially-locked seeker commands a reduced turn toward the lead
    /// point (the commitment scales with lock, never reverses it).
    /// </summary>
    [Fact]
    public void Partial_Lock_Reduces_The_Notched_Command_But_Never_Reverses_It()
    {
        var los = new Vec3(5_000, 0, 0);
        var missileVel = new Vec3(0, 1_000, 0);
        var targetVel = new Vec3(0, 1_000, 0);

        var full = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, lockEfficiency: 1.0);
        var half = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel, lockEfficiency: 0.5);

        Assert.True(full.Length > 0.0, "the full-lock parallel beam commits (the F2 lead bias)");
        Assert.InRange(half.Length, 0.0, full.Length);          // reduced, never amplified ...
        Assert.True(half.Length < full.Length, "... and strictly less than the full-lock commitment");
        // The direction is preserved - the lock scales the commitment, never redirects it.
        Assert.Equal(full.X / full.Length, half.X / half.Length, 9);
        Assert.Equal(full.Y / full.Length, half.Y / half.Length, 9);
    }
}
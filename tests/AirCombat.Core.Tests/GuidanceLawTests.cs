using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.3(a): the proportional-navigation law in isolation (<see cref="GuidanceLaw"/>) — the
/// pure math the live <c>Steer</c> calls. These test the law's physics directly (no sim, no
/// RNG): the collision-course fixed point, the closing-speed clamp and its beam-authority
/// floor (the honest PN beam weakness T4.3(d) exploits — reduced authority on a beam aspect,
/// never a reversed command and never a hard zero for a moving missile), the
/// <c>N·V_c·λ̇</c> magnitude and lateral direction, and the law's linearity in the closing
/// speed and the LOS rate.
/// </summary>
public class GuidanceLawTests
{
    /// <summary>
    /// A collision course is the PN fixed point: the relative velocity lies along the LOS,
    /// so the LOS is not rotating (<c>v⊥ = 0</c>) and the law commands nothing — the missile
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
    /// is the PN beam weakness the defender's notch/beam evasion (T4.3(d)) exploits — modelled
    /// honestly. The geometry here is a target receding along the LOS <i>and</i> drifting
    /// tangentially: without the clamp the command would reverse (point south); with it, zero.
    /// </summary>
    [Fact]
    public void NonClosingAspect_Commands_Nothing_Not_A_Reversed_Command()
    {
        // The missile is stationary; the target 1 km ahead recedes east at 100 m/s and drifts
        // north at 50 m/s. The radial (LOS) relative motion is positive (receding), so the
        // closing speed clamps to zero and the command is zero — not the reversed command a
        // textbook PN gain would produce.
        var missileVel = Vec3.Zero;
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(100, 50, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.Length, 9); // clamped to zero, never reversed
    }

    /// <summary>
    /// The law's core: an off-axis closing geometry commands <c>N·V_c·λ̇</c> — lateral
    /// (perpendicular to the LOS), in the direction the LOS is drifting, scaled by the closing
    /// speed. The missile flies east+closing while drifting south of the LOS; the stationary
    /// target therefore drifts north in the LOS, and PN turns the missile north to null it.
    /// </summary>
    [Fact]
    public void OffAxisClosing_Commands_N_Vc_LambdaDot_Laterally()
    {
        // Missile 1 km from a stationary target dead east, flying east at 300 m/s (closing)
        // and south at 200 m/s (off-axis). The LOS drifts north at λ̇ = v⊥/|r| = 200/1000 =
        // 0.2 rad/s; the closing speed is V_c = 300 m/s. The command is N·V_c·λ̇ =
        // 4 · 300 · 0.2 = 240 m/s², directed north (perpendicular to the LOS, turning the
        // missile back onto the drifting LOS).
        var missileVel = new Vec3(300, -200, 0);
        var los = new Vec3(1_000, 0, 0);
        var targetVel = Vec3.Zero;

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.X, 6);        // no component along the LOS (purely lateral)
        Assert.Equal(240.0, cmd.Y, 6);      // N·V_c·λ̇ = 4 · 300 · 0.2, north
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

        Assert.Equal(2 * slow.Y, fast.Y, 6); // V_c doubled (300 → 600), command doubled
    }

    /// <summary>
    /// The law is linear in the LOS rate: doubling the off-axis (tangential) relative motion —
    /// hence <c>λ̇</c> — doubles the command.
    /// </summary>
    [Fact]
    public void Command_Doubles_With_LosRate()
    {
        var los = new Vec3(1_000, 0, 0);
        var targetVel = Vec3.Zero;

        var slow = GuidanceLaw.PnAcceleration(new Vec3(300, -200, 0), los, los.Length, targetVel);
        var fast = GuidanceLaw.PnAcceleration(new Vec3(300, -400, 0), los, los.Length, targetVel);

        Assert.Equal(2 * slow.Y, fast.Y, 6); // λ̇ doubled (v⊥ 200 → 400), command doubled
    }

    /// <summary>
    /// The beam-authority floor: at a non-closing aspect with the missile still flying, the
    /// command degrades to a reduced residual in the drift direction instead of vanishing.
    /// This is the overshoot recovery — a missile that has flown past a breaking target keeps
    /// a residual turn authority (the real seeker's autopilot does not go limp on a beam
    /// aspect) instead of flying straight past and expiring kilometres away. The residual is
    /// <c>N·(floor·|v_missile|)·λ̇</c> — small: the notch weakness stays honest (a held
    /// perfect break still defeats the missile), it is no longer a hard zero.
    /// </summary>
    [Fact]
    public void NonClosingAspect_MovingMissile_Commands_Floored_Residual_Not_Zero()
    {
        // The missile flies east at 1000 m/s; the target 1 km ahead recedes east at 1200 m/s
        // (outrunning it along the LOS) and drifts north at 50 m/s. The radial relative motion
        // is +200 m/s (receding), so the clamp floors the closing speed at
        // 0.05 · 1000 = 50 m/s; the command is N · 50 · (50/1000) = 10 m/s² north — the drift
        // direction (the residual turns toward the LOS drift), never reversed (textbook PN
        // would command 4 · (−200) · 0.05 = −40 m/s² south) and never zero (the hard clamp).
        var missileVel = new Vec3(1000, 0, 0);
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(1_200, 50, 0);

        var cmd = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.X, 6);        // no component along the LOS (purely lateral)
        Assert.Equal(10.0, cmd.Y, 6);       // N · floor · λ̇ = 4 · 50 · 0.05, north (the drift)
        Assert.Equal(0.0, cmd.Z, 6);
        Assert.Equal(10.0, cmd.Length, 6);
    }

    /// <summary>
    /// The floor is the missile's own residual authority, not a licence to out-track the
    /// defender: at the same drift and range, the floored residual command is a small fraction
    /// of the closing-scaled command the same geometry produces while closing. The beam
    /// weakness T4.3(d) exploits is reduced, not restored — a held perfect break still beats
    /// the missile.
    /// </summary>
    [Fact]
    public void BeamAuthority_Residual_Is_A_Small_Fraction_Of_Closing_Command()
    {
        var los = new Vec3(1_000, 0, 0);
        var missileVel = new Vec3(1_000, 0, 0);

        // Same drift (50 m/s north), two aspects: the receding target (outrunning the missile
        // along the LOS — floored residual) vs a head-on closing target (west at 800 m/s into
        // the missile's east at 1000 — V_c = 1800, full closing-scaled command).
        var receding = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, new Vec3(1_200, 50, 0));
        var closing = GuidanceLaw.PnAcceleration(missileVel, los, los.Length, new Vec3(-800, 50, 0));

        // The residual is the 5% floor; the closing command scales with V_c = 1800 m/s.
        Assert.Equal(10.0, receding.Y, 6);                 // 4 · (0.05·1000) · 0.05
        Assert.Equal(360.0, closing.Y, 6);                 // 4 · 1800 · 0.05
        Assert.True(receding.Length < 0.05 * closing.Length,
            "the beam residual must stay a small fraction of the closing command — the notch weakness");
    }

    /// <summary>
    /// A stationary missile has no floor: authority scales with the missile's own speed, so a
    /// jet (or a missile) that has bled to a standstill commands nothing at a non-closing
    /// aspect — the residual is a property of the airframe's speed, not a free turn authority.
    /// </summary>
    [Fact]
    public void StationaryMissile_NonClosing_Still_Commands_Nothing()
    {
        var los = new Vec3(1_000, 0, 0);
        var targetVel = new Vec3(1_200, 50, 0); // receding + drifting

        var cmd = GuidanceLaw.PnAcceleration(Vec3.Zero, los, los.Length, targetVel);

        Assert.Equal(0.0, cmd.Length, 9); // floor = 0.05 · 0 = 0: no authority, no command
    }

    /// <summary>
    /// The navigation constant is the classic mid-range gain (4), in the standard 3–5 band:
    /// N = 3 is the stability minimum, higher N converges faster but amplifies seeker noise.
    /// </summary>
    [Fact]
    public void NavigationGain_Is_The_Classic_MidRange_Value()
    {
        Assert.Equal(4.0, GuidanceLaw.NavigationGain, 9);
        Assert.InRange(GuidanceLaw.NavigationGain, 3.0, 5.0);
    }
}
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the maneuvering-aware seeker filter (<see cref="KalmanTrack"/>, P3): that it
/// tracks a turning target's velocity (a constant-velocity model cannot), that it beats the
/// old CV <see cref="Track"/> on a turn, and that it stays smooth on a steady target.
/// </summary>
public class KalmanTrackTests
{
    private static double AngleBetween(Vec3 a, Vec3 b)
    {
        var cos = MathUtil.Clamp(Vec3.Dot(a, b) / (a.Length * b.Length), -1, 1);
        return Math.Acos(cos);
    }

    [Fact]
    public void Kalman_Tracks_A_Turning_Targets_Velocity_Better_Than_CV()
    {
        // A target flying a circle: radius 1500 m, speed 300 m/s -> turn rate 0.2 rad/s
        // (a hard ~3.6 g evading turn). The seeker sees a noisy position fix each tick.
        const double R = 1_500, V = 300, omega = V / R;
        const double dt = 0.1;
        var center = new Vec3(20_000, 20_000, 8_000);

        var kalman = new KalmanTrack(measSigma: 15);
        // The CV baseline, at the comparison constants the test has always used: the
        // pre-P1 filter shape (position α = 0.5, velocity β = 0.1) translated to the
        // dt-aware time constants at the 0.1 s tick - τ = gap·(1 − gain)/gain: 0.1 s and
        // 0.1·0.9/0.1 = 0.9 s. (P1 retuned the sensor tracks; this comparison pins that
        // the adaptive Kalman still beats a plain CV filter on a turn.)
        var cv = new Track(positionTau: 0.1, velocityTau: 0.9);

        var rng = new Random(42);
        var ticks = 100; // 10 s
        for (var i = 0; i < ticks; i++)
        {
            var t = i * dt;
            var truePos = center + new Vec3(R * Math.Cos(omega * t), R * Math.Sin(omega * t), 0);
            var meas = truePos + new Vec3(
                (rng.NextDouble() * 2 - 1) * 15,
                (rng.NextDouble() * 2 - 1) * 15,
                (rng.NextDouble() * 2 - 1) * 7.5);
            kalman.Update(meas, t);
            cv.Update(meas, t);
        }

        var tEnd = ticks * dt;
        var trueVel = new Vec3(-R * omega * Math.Sin(omega * tEnd), R * omega * Math.Cos(omega * tEnd), 0);

        var kalmanErr = AngleBetween(kalman.Velocity, trueVel);
        var cvErr = AngleBetween(cv.Velocity, trueVel);

        Assert.True(kalmanErr < 0.2,
            $"Kalman velocity should track the turn (angle err {kalmanErr:F3} rad, est {kalman.Velocity}, true {trueVel})");
        Assert.True(kalmanErr < cvErr,
            $"Kalman ({kalmanErr:F3} rad) should beat the CV track ({cvErr:F3} rad) on a turn");
    }

    [Fact]
    public void Kalman_Stays_Smooth_On_A_Steady_Target()
    {
        // A target flying straight at constant velocity: the filter should converge to a
        // steady velocity estimate (not oscillate), and the position should track closely.
        const double dt = 0.1;
        var pos = new Vec3(20_000, 20_000, 8_000);
        var vel = new Vec3(100, 200, 10);

        var kalman = new KalmanTrack(measSigma: 15);
        var rng = new Random(7);
        var ticks = 100;
        for (var i = 0; i < ticks; i++)
        {
            pos = pos + vel * dt;
            var meas = pos + new Vec3(
                (rng.NextDouble() * 2 - 1) * 15,
                (rng.NextDouble() * 2 - 1) * 15,
                (rng.NextDouble() * 2 - 1) * 7.5);
            kalman.Update(meas, i * dt);
        }

        Assert.True((kalman.Velocity - vel).Length < 20,
            $"Velocity estimate should converge to the true velocity (err {(kalman.Velocity - vel).Length:F1} m/s)");
        Assert.True((kalman.Position - pos).Length < 40,
            $"Position estimate should track the target (err {(kalman.Position - pos).Length:F1} m)");
    }

    [Fact]
    public void ColdTrack_FirstFix_Carries_No_Velocity_The_Second_Fills_It()
    {
        // The acquisition transient's filter half (the seeker acquisition fix): a cold
        // track's first fix knows position only - the velocity channel is zero - and the
        // guidance law must not steer on it (HasVelocityEstimate is the gate). The second
        // fix fills the velocity by two-point finite difference, the real cold seeker's
        // initialization, instead of converging from zero over several fixes - during
        // which the PN law's N*Vc/dist gain amplifies the error into a large wrong-way
        // command, worst at close range (the measured 395 m/s error at 282 m -> a
        // 3729 m/s^2 command, a 50 g slam that bled the missile out and zigzagged past
        // the fuse).
        //
        // The noise level is the close-range seeker's (sigma 2 m): the FD velocity carries
        // the differentiation noise (sigma*sqrt(2)/dt ~ 28 m/s per axis at dt 0.1 s), far
        // inside the true velocity's magnitude - vs the zero estimate's full 224 m/s error.
        const double dt = 0.1;
        var pos = new Vec3(20_000, 20_000, 8_000);
        var vel = new Vec3(100, 200, 10);

        var kalman = new KalmanTrack(measSigma: 2);
        var rng = new Random(42);

        // First fix: position known, velocity unknown.
        pos += vel * dt;
        kalman.Update(pos + Noise(rng, 2.0), 0.0);
        Assert.True(kalman.HasFix);
        Assert.False(kalman.HasVelocityEstimate,
            "the first fix carries no velocity estimate - guidance must hold its steer this tick");
        Assert.Equal(0.0, kalman.Velocity.Length, 9);

        // Second fix: the finite difference fills the velocity.
        pos += vel * dt;
        kalman.Update(pos + Noise(rng, 2.0), dt);
        Assert.True(kalman.HasVelocityEstimate);
        Assert.True((kalman.Velocity - vel).Length < 100,
            $"the two-point velocity should land near the truth immediately (err {(kalman.Velocity - vel).Length:F1} m/s; the zero estimate's error was {vel.Length:F1} m/s)");

        // And the filter still converges (the FD velocity is noisy; the fixes refine it).
        for (var i = 2; i < 100; i++)
        {
            pos += vel * dt;
            kalman.Update(pos + Noise(rng, 2.0), i * dt);
        }
        Assert.True((kalman.Velocity - vel).Length < 20,
            $"Velocity estimate should still converge (err {(kalman.Velocity - vel).Length:F1} m/s)");
    }

    [Fact]
    public void Seed_Carries_The_Velocity_From_The_Start()
    {
        // The midcourse handoff's other half: a seeker taking over from a fresh guidance
        // estimate seeds the track with it - the fire-control picture already carries the
        // target's velocity, and a cold track would zero it (the same acquisition
        // transient). The seeded track has a velocity estimate before its first fix and
        // steers immediately; the fixes then refine the seed, not overwrite it.
        const double dt = 0.1;
        var pos = new Vec3(20_000, 20_000, 8_000);
        var vel = new Vec3(100, 200, 10);
        var acc = new Vec3(2.0, -1.0, 0.0);

        var kalman = new KalmanTrack(measSigma: 15);
        kalman.Seed(pos, vel, acc, time: 5.0);

        Assert.True(kalman.HasFix);
        Assert.True(kalman.HasVelocityEstimate, "a seeded track carries a velocity from the start");
        Assert.Equal(vel, kalman.Velocity);
        Assert.Equal(pos, kalman.Position);
        Assert.Equal(acc, kalman.Acceleration);
        Assert.Equal(5.0, kalman.LastTime, 9);

        // The target keeps flying straight from the seed: the fixes refine the seed
        // (converge to the truth), they do not break it.
        var rng = new Random(7);
        for (var i = 1; i < 100; i++)
        {
            pos += vel * dt;
            kalman.Update(pos + Noise(rng, 15.0), 5.0 + i * dt);
        }
        Assert.True((kalman.Velocity - vel).Length < 20,
            $"the seeded velocity should hold and refine (err {(kalman.Velocity - vel).Length:F1} m/s)");
        Assert.True((kalman.Position - pos).Length < 40,
            $"Position estimate should track the target (err {(kalman.Position - pos).Length:F1} m)");
    }

    private static Vec3 Noise(Random rng, double sigma) => new(
        (rng.NextDouble() * 2 - 1) * sigma,
        (rng.NextDouble() * 2 - 1) * sigma,
        (rng.NextDouble() * 2 - 1) * sigma * 0.5);
}

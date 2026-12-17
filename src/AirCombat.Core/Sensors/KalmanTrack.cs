using AirCombat.Core.Vectors;

namespace AirCombat.Core.Sensors;

/// <summary>
/// A maneuvering-aware Kalman filter for a missile seeker (P3).
///
/// <para>Unlike the constant-velocity <see cref="Track"/> used by the radar sensors, this is a
/// <b>constant-acceleration (CA)</b> filter whose state is <c>[position, velocity, acceleration]</c>
/// and whose process noise <i>adapts</i> to the target's maneuvering.</para>
///
/// <para><b>Why.</b> A constant-velocity model cannot represent a turn. Against an evading
/// (turning) target its velocity estimate lags, so the guidance lead point is systematically off
/// and the IR missile misses by ~300 m - far outside the 18 m proximity fuse. The CA model
/// includes the acceleration, so it predicts the turn; and the adaptive process noise raises the
/// filter gain when the target maneuvers (a large innovation) and lowers it when the target is
/// steady (a small innovation, just measurement noise). That is the fix for both halves of the
/// old problem at once: it tracks a hard turn <i>and</i> stays smooth on a steady target, where a
/// single fixed gain could not do both.</para>
///
/// <para><b>Determinism.</b> The filter draws no RNG of its own - the measurement noise is applied
/// by the caller (the weapons system) from the sim's RNG - so it preserves the sim's determinism.</para>
/// </summary>
public sealed class KalmanTrack
{
    // State layout: [px, py, pz, vx, vy, vz, ax, ay, az]
    private const int N = 9;

    /// <summary>Seeker position-error sigma (m); the measurement noise. Settable because it scales with range.</summary>
    public double MeasSigma { get; set; }

    private readonly double _minAccSigma, _maxAccSigma;

    private double[] _x = new double[N];
    private double[,] _p = new double[N, N];

    /// <summary>Adaptive acceleration process noise (the "maneuvering" intensity).</summary>
    private double _accSigma;

    /// <summary>Smoothed normalized-innovation-squared (drives the adaptation).</summary>
    private double _nisAvg = 3.0;
    private double _lastNis;

    private bool _hasFix;
    private double _lastTime;
    private int _fixCount;
    private Vec3 _prevMeas;

    /// <summary>Estimated target position (meters).</summary>
    public Vec3 Position => new(_x[0], _x[1], _x[2]);
    /// <summary>Estimated target velocity (m/s).</summary>
    public Vec3 Velocity => new(_x[3], _x[4], _x[5]);
    /// <summary>Estimated target acceleration (m/s^2).</summary>
    public Vec3 Acceleration => new(_x[6], _x[7], _x[8]);
    /// <summary>Whether the filter has received at least one measurement.</summary>
    public bool HasFix => _hasFix;
    /// <summary>Sim time (s) of the most recent measurement.</summary>
    public double LastTime => _lastTime;

    /// <summary>
    /// Whether the filter carries a velocity estimate: a cold track's velocity starts at
    /// zero and the <b>two-point initialization</b> fills it on the second fix; a
    /// <see cref="Seed">seeded</see> track carries one from the start. Guidance must not
    /// steer on a track without one - the PN law's gain amplifies the zero-velocity error
    /// into a large wrong-way command (the acquisition transient).
    /// </summary>
    public bool HasVelocityEstimate => _fixCount >= 2;

    /// <param name="measSigma">Seeker position-error sigma in meters.</param>
    /// <param name="accSigma">Initial acceleration process noise (m/s^2).</param>
    /// <param name="minAccSigma">Floor on the adaptive process noise (steady target -> smooth).</param>
    /// <param name="maxAccSigma">Ceiling on the adaptive process noise (hard turn -> responsive).
    /// Sized above a fighter's max sustained turn (~8 g ~ 78 m/s^2) so the filter can follow a
    /// hard evading turn instead of lagging it (P3).</param>
    public KalmanTrack(double measSigma, double accSigma = 6.0,
        double minAccSigma = 1.0, double maxAccSigma = 100.0)
    {
        MeasSigma = Math.Max(1e-3, measSigma);
        _accSigma = accSigma;
        _minAccSigma = minAccSigma;
        _maxAccSigma = maxAccSigma;
    }

    /// <summary>
    /// Seed the filter with an existing estimate instead of a cold start (the seeker's
    /// midcourse handoff): the fire-control picture already carries the target's velocity,
    /// and a cold track would zero it - the guidance law amplifies the zero-velocity error
    /// into a large wrong-way command (the acquisition transient). The state is set directly;
    /// the covariance starts large (as a cold init) so the seeker's own fixes pull the
    /// position in fast while the seeded velocity is refined, not overwritten.
    /// </summary>
    /// <param name="position">The estimated target position (m).</param>
    /// <param name="velocity">The estimated target velocity (m/s).</param>
    /// <param name="acceleration">The estimated target acceleration (m/s^2).</param>
    /// <param name="time">The estimate's time base (the same clock as <see cref="Update"/>).</param>
    public void Seed(Vec3 position, Vec3 velocity, Vec3 acceleration, double time)
    {
        _x[0] = position.X; _x[1] = position.Y; _x[2] = position.Z;
        _x[3] = velocity.X; _x[4] = velocity.Y; _x[5] = velocity.Z;
        _x[6] = acceleration.X; _x[7] = acceleration.Y; _x[8] = acceleration.Z;
        InitCovariance();
        _hasFix = true;
        _lastTime = time;
        _fixCount = 2; // the velocity is known: the two-point initialization is not needed
        _prevMeas = position;
    }

    /// <summary>Fold a new (noisy) position measurement into the filter: predict, update, adapt.</summary>
    public void Update(Vec3 measurement, double time)
    {
        if (!_hasFix)
        {
            // Initialize: position to the measurement, zero velocity/acceleration, and a large
            // covariance so the first few fixes are trusted (high gain) until the velocity
            // converges. (A seeker acquires on a fresh target; it has no prior velocity.)
            // The measurement is kept for the two-point velocity initialization on the next
            // fix - see below.
            _x[0] = measurement.X; _x[1] = measurement.Y; _x[2] = measurement.Z;
            _x[3] = _x[4] = _x[5] = 0;
            _x[6] = _x[7] = _x[8] = 0;
            InitCovariance();
            _hasFix = true;
            _lastTime = time;
            _prevMeas = measurement;
            _fixCount = 1;
            return;
        }

        var dt = Math.Max(1e-6, time - _lastTime);
        _lastTime = time;

        if (_fixCount == 1)
        {
            // Two-point velocity initialization: a cold track's velocity starts at zero, and
            // converging from zero takes several fixes - during which the guidance law
            // amplifies the error (PN's N*Vc/dist gain) into a large wrong-way command, worst
            // at close range (measured: a 395 m/s velocity error at 282 m -> a 3729 m/s^2
            // command, a 50 g slam that bled the missile out and oscillated past the fuse).
            // A real cold seeker estimates velocity from two positions, so do it here: the
            // second fix seeds the velocity channel with the finite difference, and the
            // covariance carries the differentiation noise (two positions, sigma each).
            _x[3] = (measurement.X - _prevMeas.X) / dt;
            _x[4] = (measurement.Y - _prevMeas.Y) / dt;
            _x[5] = (measurement.Z - _prevMeas.Z) / dt;
            var sigmaV = 2.0 * MeasSigma * MeasSigma / (dt * dt);
            for (var i = 3; i < 6; i++) _p[i, i] = Math.Max(_p[i, i], sigmaV);
            _fixCount = 2;
        }

        Predict(dt);
        UpdateWith(measurement);
        Adapt();
    }

    /// <summary>Large initial covariance: trust the early fixes so the velocity converges fast.</summary>
    private void InitCovariance()
    {
        for (var i = 0; i < N; i++)
            for (var j = 0; j < N; j++)
                _p[i, j] = 0;
        for (var i = 0; i < 3; i++) _p[i, i] = 100.0 * 100.0;  // position: 100 m
        for (var i = 3; i < 6; i++) _p[i, i] = 100.0 * 100.0;  // velocity: 100 m/s
        for (var i = 6; i < 9; i++) _p[i, i] = 10.0 * 10.0;    // acceleration: 10 m/s^2
    }

    /// <summary>Predict the state and covariance forward by <paramref name="dt"/> (x'=Fx, P'=FPF^T+Q).</summary>
    private void Predict(double dt)
    {
        var x = _x;
        var dt2 = dt * dt;

        // State: x' = F x.
        var nx = new double[N];
        nx[0] = x[0] + x[3] * dt + x[6] * dt2 * 0.5;
        nx[1] = x[1] + x[4] * dt + x[7] * dt2 * 0.5;
        nx[2] = x[2] + x[5] * dt + x[8] * dt2 * 0.5;
        nx[3] = x[3] + x[6] * dt;
        nx[4] = x[4] + x[7] * dt;
        nx[5] = x[5] + x[8] * dt;
        nx[6] = x[6]; nx[7] = x[7]; nx[8] = x[8];
        Array.Copy(nx, x, N);

        // Transition matrix F (9x9).
        var f = new double[N, N];
        f[0, 0] = 1; f[0, 3] = dt; f[0, 6] = dt2 * 0.5;
        f[1, 1] = 1; f[1, 4] = dt; f[1, 7] = dt2 * 0.5;
        f[2, 2] = 1; f[2, 5] = dt; f[2, 8] = dt2 * 0.5;
        f[3, 3] = 1; f[3, 6] = dt;
        f[4, 4] = 1; f[4, 7] = dt;
        f[5, 5] = 1; f[5, 8] = dt;
        f[6, 6] = 1; f[7, 7] = 1; f[8, 8] = 1;

        // Process noise Q (white-noise acceleration), scaled by the adaptive sigma^2.
        var q = _accSigma * _accSigma;
        var qq = new double[N, N];
        qq[0, 0] = q * dt2 * dt2 * 0.25; qq[0, 3] = q * dt2 * dt * 0.5; qq[0, 6] = q * dt2 * 0.5;
        qq[1, 1] = q * dt2 * dt2 * 0.25; qq[1, 4] = q * dt2 * dt * 0.5; qq[1, 7] = q * dt2 * 0.5;
        qq[2, 2] = q * dt2 * dt2 * 0.25; qq[2, 5] = q * dt2 * dt * 0.5; qq[2, 8] = q * dt2 * 0.5;
        qq[3, 3] = q * dt2; qq[3, 6] = q * dt;
        qq[4, 4] = q * dt2; qq[4, 7] = q * dt;
        qq[5, 5] = q * dt2; qq[5, 8] = q * dt;
        qq[6, 6] = q; qq[7, 7] = q; qq[8, 8] = q;
        for (var i = 0; i < N; i++)
            for (var j = i + 1; j < N; j++)
                qq[j, i] = qq[i, j];

        // P' = F P F^T + Q.
        var fp = new double[N, N];
        for (var i = 0; i < N; i++)
            for (var k = 0; k < N; k++)
            {
                var fki = f[i, k];
                if (fki == 0) continue;
                for (var j = 0; j < N; j++)
                    fp[i, j] += fki * _p[k, j];
            }
        for (var i = 0; i < N; i++)
            for (var j = 0; j < N; j++)
            {
                var s = 0.0;
                for (var k = 0; k < N; k++)
                    s += fp[i, k] * f[j, k];
                _p[i, j] = s + qq[i, j];
            }
        Symmetrize();
    }

    /// <summary>Kalman update for a position-only measurement (H = [I_3, 0, 0]).</summary>
    private void UpdateWith(Vec3 z)
    {
        // Innovation y = z - Hx (the measured position minus the predicted position).
        var y = new double[3] { z.X - _x[0], z.Y - _x[1], z.Z - _x[2] };

        // S = H P H^T + R = the top-left 3x3 block of P plus the measurement noise.
        var r = MeasSigma * MeasSigma;
        var s = new double[3, 3];
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
                s[i, j] = _p[i, j];
        s[0, 0] += r; s[1, 1] += r; s[2, 2] += r;

        var sinv = Invert3(s);

        // Gain K = P H^T S^-1 (9x3): the first three columns of P, times S^-1.
        var k = new double[N, 3];
        for (var i = 0; i < N; i++)
            for (var j = 0; j < 3; j++)
                k[i, j] = _p[i, 0] * sinv[0, j] + _p[i, 1] * sinv[1, j] + _p[i, 2] * sinv[2, j];

        // State: x = x + K y.
        for (var i = 0; i < N; i++)
            _x[i] += k[i, 0] * y[0] + k[i, 1] * y[1] + k[i, 2] * y[2];

        // Covariance: P = (I - K H) P = P - K * (first three rows of P). Compute into a fresh
        // matrix to avoid read/write aliasing, then re-symmetrize for numerical stability.
        var np = new double[N, N];
        for (var i = 0; i < N; i++)
            for (var j = 0; j < N; j++)
                np[i, j] = _p[i, j] - (k[i, 0] * _p[0, j] + k[i, 1] * _p[1, j] + k[i, 2] * _p[2, j]);
        for (var i = 0; i < N; i++)
            for (var j = 0; j < N; j++)
                _p[i, j] = 0.5 * (np[i, j] + np[j, i]);

        // Normalized innovation squared: y^T S^-1 y. For a 3-D Gaussian, E[NIS] = 3.
        _lastNis = y[0] * (sinv[0, 0] * y[0] + sinv[0, 1] * y[1] + sinv[0, 2] * y[2])
                 + y[1] * (sinv[1, 0] * y[0] + sinv[1, 1] * y[1] + sinv[1, 2] * y[2])
                 + y[2] * (sinv[2, 0] * y[0] + sinv[2, 1] * y[1] + sinv[2, 2] * y[2]);
    }

    /// <summary>
    /// Adapt the acceleration process noise to the observed maneuvering. The smoothed NIS
    /// trends toward 3: above 3 the target is turning harder than the model assumes (raise the
    /// gain to follow the turn); below 3 it is steady (lower the gain to smooth the noise).
    /// </summary>
    private void Adapt()
    {
        _nisAvg = 0.8 * _nisAvg + 0.2 * _lastNis;
        var ratio = _nisAvg / 3.0;
        _accSigma *= Math.Sqrt(MathUtil.Clamp(ratio, 0.6, 1.6));
        _accSigma = MathUtil.Clamp(_accSigma, _minAccSigma, _maxAccSigma);
    }

    private void Symmetrize()
    {
        for (var i = 0; i < N; i++)
            for (var j = i + 1; j < N; j++)
            {
                var m = 0.5 * (_p[i, j] + _p[j, i]);
                _p[i, j] = m; _p[j, i] = m;
            }
    }

    /// <summary>Analytic 3x3 matrix inverse (cofactor / determinant).</summary>
    private static double[,] Invert3(double[,] m)
    {
        var (a, b, c, d, e, f, g, h, i) =
            (m[0, 0], m[0, 1], m[0, 2], m[1, 0], m[1, 1], m[1, 2], m[2, 0], m[2, 1], m[2, 2]);
        var det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        var id = 1.0 / det;
        var r = new double[3, 3];
        r[0, 0] = (e * i - f * h) * id;
        r[0, 1] = (c * h - b * i) * id;
        r[0, 2] = (b * f - c * e) * id;
        r[1, 0] = (f * g - d * i) * id;
        r[1, 1] = (a * i - c * g) * id;
        r[1, 2] = (c * d - a * f) * id;
        r[2, 0] = (d * h - e * g) * id;
        r[2, 1] = (b * g - a * h) * id;
        r[2, 2] = (a * e - b * d) * id;
        return r;
    }
}

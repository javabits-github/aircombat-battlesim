using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile energy model (T2.1): a boost/sustain/coast model with mass flow, thrust,
/// drag (with a Mach factor), gravity, and an aero-g-limited turn. This replaces the legacy
/// constant-speed model (speed snapped to the design value every tick, a range timer for the
/// end condition) with a physical one: the missile accelerates under thrust, decelerates
/// under drag and gravity, and runs out of energy when its propellant is exhausted and its
/// speed falls below a floor.
///
/// <para><b>Pure and testable.</b> Every method is a static function of its inputs (a
/// <see cref="MissileType"/>, a <see cref="Missile"/>, a <see cref="Weather"/>, and scalars)
/// — no RNG, no hidden state — so it preserves the sim's determinism and can be unit-tested
/// in isolation.</para>
///
/// <para><b>Backward compatible.</b> A <see cref="MissileType"/> without the energy fields
/// (<see cref="HasEnergyModel"/> is false) is not stepped by this model: the weapons system
/// keeps the legacy constant-speed behaviour for it. A missile that declares the fields gets
/// the physical model.</para>
/// </summary>
public static class MissileKinematics
{
    /// <summary>
    /// The speed floor (m/s): once the propellant is exhausted, a missile whose speed has
    /// fallen below this is "out of energy" (it can no longer fly effectively and will
    /// stall). This is the physical end condition that replaces the range timer.
    /// </summary>
    public const double SpeedFloor = 120.0;

    /// <summary>
    /// Induced-drag factor (dimensionless): the lift-induced drag coefficient is
    /// <c>K·cl²</c>. A missile has a low wing aspect ratio, so this is larger than an
    /// aircraft's. It is a lumped constant (not per-missile data) for now; T2.1d may make it
    /// a data field if calibration needs per-type tuning.
    /// </summary>
    private const double KInduced = 0.2;

    /// <summary>
    /// Whether this missile type declares the energy-model fields (a positive launch mass,
    /// propellant mass, reference area and zero-lift drag). A type without them falls back
    /// to the legacy constant-speed model.
    /// </summary>
    public static bool HasEnergyModel(MissileType t) =>
        t.LaunchMass > 0 && t.PropellantMass > 0 && t.ReferenceArea > 0 && t.Cd0 > 0;

    // --- Mass model ---------------------------------------------------------------

    /// <summary>
    /// The missile's mass (kg) at a given age: the launch mass minus the propellant burned
    /// so far. The propellant burns at a constant rate over the total burn time, so the mass
    /// falls linearly from <see cref="MissileType.LaunchMass"/> to the dry mass
    /// (<c>LaunchMass − PropellantMass</c>) at burnout and stays there.
    /// </summary>
    public static double MassAt(MissileType t, double age)
    {
        if (!HasEnergyModel(t)) return 1.0;
        var burn = t.TotalBurnTime;
        if (burn <= 0) return t.LaunchMass;
        var fraction = MathUtil.Clamp(age / burn, 0.0, 1.0);
        return t.LaunchMass - t.PropellantMass * fraction;
    }

    /// <summary>Whether the propellant is exhausted (the age is past the total burn time).</summary>
    public static bool PropellantExhausted(MissileType t, double age) =>
        HasEnergyModel(t) && t.TotalBurnTime > 0 && age >= t.TotalBurnTime;

    // --- Thrust model -------------------------------------------------------------

    /// <summary>
    /// The thrust (N) at a given age: <see cref="MissileType.BoostThrust"/> during the boost
    /// phase, <see cref="MissileType.SustainThrust"/> during the sustain phase, and zero
    /// after burnout (coast).
    /// </summary>
    public static double ThrustAt(MissileType t, double age)
    {
        if (!HasEnergyModel(t)) return 0.0;
        if (age < t.BoostTime) return t.BoostThrust;
        if (age < t.BoostTime + t.SustainTime) return t.SustainThrust;
        return 0.0;
    }

    // --- Atmosphere ---------------------------------------------------------------

    /// <summary>
    /// The speed of sound (m/s) at an altitude, from a simple ISA model: 340.3 m/s at sea
    /// level, falling with the tropospheric lapse rate to ~296 m/s at the 11 km tropopause,
    /// then constant through the stratosphere.
    /// </summary>
    public static double SpeedOfSound(double altitude)
    {
        const double t0 = 288.15;      // K at sea level
        const double a0 = 340.3;        // m/s at sea level
        const double lapse = 0.0065;    // K/m (troposphere)
        const double tropopause = 11_000.0; // m
        var t = altitude < tropopause ? t0 - lapse * altitude : t0 - lapse * tropopause;
        return a0 * Math.Sqrt(t / t0);
    }

    /// <summary>
    /// The wave-drag fraction: the extra drag (as a multiple of <c>Cd0</c>) from the
    /// transonic/supersonic wave drag, shaped like a real slender body's (T4.1a). Zero
    /// below Mach 0.8, it rises through the transonic drag-divergence region to a peak
    /// (2× <c>Cd0</c>) near Mach 1.1, then — the key physical feature — <b>decays</b> back
    /// toward a plateau (1.5× <c>Cd0</c>) as the shock system stabilizes well above Mach 1,
    /// settling there by ~Mach 2.5 and holding. This is what makes a fast missile pay a
    /// real drag penalty near Mach 1 while coasting at a *lower* supersonic drag than the
    /// old curve (which rose to 2× <c>Cd0</c> and held it): a missile that burns off to
    /// Mach 2+ keeps ~half the wave penalty, so it bleeds less speed on a long coast and
    /// is still fast enough to track its target in the terminal phase.
    /// </summary>
    internal static double WaveDragFraction(double mach)
    {
        const double riseStart = 0.8, peakMach = 1.1, peak = 1.0, plateau = 0.5, settleMach = 2.5;
        if (mach < riseStart) return 0.0;
        if (mach < peakMach) return peak * (mach - riseStart) / (peakMach - riseStart);        // 0 → peak (drag divergence)
        if (mach < settleMach) return plateau + (peak - plateau) * (settleMach - mach) / (settleMach - peakMach); // peak → plateau
        return plateau; // high-Mach plateau (1.5× Cd0)
    }

    // --- Drag ---------------------------------------------------------------------

    /// <summary>
    /// The drag force (N) at a given speed, altitude, age and load factor: the dynamic
    /// pressure times the reference area times the drag coefficient. The coefficient is the
    /// zero-lift drag (scaled by the Mach wave-drag factor) plus the lift-induced drag from
    /// the turn (<c>K·cl²</c>, with the lift coefficient bounded by <see cref="MissileType.ClMax"/>).
    /// The lift estimate uses the missile's <b>current</b> mass at <paramref name="age"/>
    /// (T4.1a): a missile that has burned its propellant is lighter, so the same load factor
    /// needs less lift (a lower <c>cl</c>) and pays less induced drag than it would at
    /// launch mass. At low dynamic pressure the <c>cl</c> estimate hits <see cref="MissileType.ClMax"/>
    /// and the mass is irrelevant (the wing is already at its limit); it matters where the
    /// lift coefficient is below the cap (high <c>q</c>: fast and/or low altitude).
    /// </summary>
    public static double Drag(MissileType t, double speed, double altitude, double age, Weather weather, double loadFactor)
    {
        if (!HasEnergyModel(t)) return 0.0;
        var rho = FlightModel.AirDensity(altitude, weather.SeaLevelDensity);
        var q = 0.5 * rho * speed * speed;
        var mach = speed / SpeedOfSound(altitude);
        var mass = MassAt(t, age); // the current mass (T4.1a): lighter after burnout → less induced drag for the same load
        // The lift coefficient for the current load factor, bounded by ClMax (a missile
        // cannot generate more lift than its max coefficient — this is the aero-g limit).
        var cl = Math.Min(t.ClMax, loadFactor * mass * FlightModel.G / Math.Max(1.0, q * t.ReferenceArea));
        var cd = t.Cd0 * (1.0 + WaveDragFraction(mach)) + KInduced * cl * cl;
        return q * t.ReferenceArea * cd;
    }

    // --- Available aero g ---------------------------------------------------------

    /// <summary>
    /// The available aero g (the maximum load factor the missile can sustain, in g) at a
    /// given speed, altitude and age: <c>q·S·ClMax / (m·g₀)</c>. At high altitude (low
    /// dynamic pressure) or low speed this falls below the design <see cref="MissileType.MaxTurnG"/>,
    /// so the missile cannot turn as hard — the physical "F-pole" / energy limit that a real
    /// missile hits. The turn is clamped to <c>min(MaxTurnG, aeroG)</c>. The mass is the
    /// missile's <b>current</b> mass at <paramref name="age"/> (T4.1a): a missile that has
    /// burned its propellant is lighter, so the same dynamic pressure supports more g.
    ///
    /// <para>The result is a load factor in g (not m/s²): it is compared directly against
    /// <see cref="MissileType.MaxTurnG"/> (also in g), so both sides of the clamp share a
    /// unit. Dividing by <see cref="FlightModel.G"/> is what makes the altitude/speed
    /// falloff actually bind — without it the raw <c>q·S·ClMax/m</c> (m/s²) numerically
    /// exceeds MaxTurnG almost everywhere and the clamp would be a no-op.</para>
    /// </summary>
    public static double AeroG(MissileType t, double speed, double altitude, double age, Weather weather)
    {
        if (!HasEnergyModel(t)) return t.MaxTurnG; // legacy: the design limit is the only limit
        var rho = FlightModel.AirDensity(altitude, weather.SeaLevelDensity);
        var q = 0.5 * rho * speed * speed;
        var mass = MassAt(t, age); // the current mass (T4.1a): lighter after burnout → more available g
        return q * t.ReferenceArea * t.ClMax / (mass * FlightModel.G);
    }

    // --- Speed integration --------------------------------------------------------

    /// <summary>
    /// Step the missile's speed by one physics step: integrate the energy equation
    /// <c>dv/dt = (T − D)/m − g·sin(γ)</c> (thrust minus drag minus the gravity component
    /// along the flight path) and cap the result at the missile's peak speed. The velocity
    /// direction is preserved (the turn is set by <c>Steer</c>); only the magnitude changes.
    /// A no-op for a missile without the energy model (the legacy constant-speed model).
    ///
    /// <para>The speed cap is the missile's peak speed: <c>max(Type.Speed, LaunchSpeed)</c>.
    /// An air-launched missile inherits the launcher's velocity and its motor boosts it to
    /// the design max, so its peak is the launch speed when that exceeds the design max
    /// (a fast launcher) — it then decays under drag from that peak. A missile launched
    /// below its design max boosts up to the design max (the cap) before decaying. The
    /// cap is a ceiling the motor can hold, not a snap: the energy equation runs every
    /// step and only the ceiling is clamped.</para>
    /// </summary>
    public static void StepSpeed(Missile m, double dt, Weather weather)
    {
        var t = m.Type;
        if (!HasEnergyModel(t) || dt <= 0) return;
        var v = Math.Max(1.0, m.Speed);
        var mass = MassAt(t, m.Age);
        var thrust = ThrustAt(t, m.Age);
        var drag = Drag(t, v, m.Pos.Z, m.Age, weather, m.LoadFactor);
        // The flight-path angle from the vertical velocity (the climb rate).
        var gamma = Math.Asin(MathUtil.Clamp(m.Vel.Z / v, -1, 1));
        var dvDt = (thrust - drag) / mass - FlightModel.G * Math.Sin(gamma);
        var cap = Math.Max(t.Speed, m.LaunchSpeed); // the peak: the design max, or a faster inherited launch
        var newV = MathUtil.Clamp(v + dvDt * dt, 0.0, cap);
        m.Vel = m.Vel.Normalized * newV;
    }

    // --- End condition ------------------------------------------------------------

    /// <summary>
    /// Whether the missile is out of energy: its propellant is exhausted <b>and</b> its
    /// speed has fallen below <see cref="SpeedFloor"/>. This is the physical end condition
    /// that replaces the legacy range timer — a missile that still has propellant (or is
    /// still flying fast) is not exhausted, even if it has flown a long way.
    /// </summary>
    public static bool IsExhausted(Missile m)
    {
        var t = m.Type;
        if (!HasEnergyModel(t)) return false; // legacy: the weapons system uses the MaxRange timer
        return PropellantExhausted(t, m.Age) && m.Speed < SpeedFloor;
    }

    // --- Launch envelope (T2.1b) ----------------------------------------------------

    /// <summary>
    /// The maximum time of flight (s) for the range integration: a safety cap so the
    /// integration always terminates. A real AAM does not fly for more than a couple of
    /// minutes; the physical exhaustion condition (propellant gone and speed below the
    /// floor) normally ends the flight well before this.
    /// </summary>
    private const double MaxTimeOfFlight = 300.0;

    /// <summary>
    /// The integration step (s) for the range estimate. Coarser than the sim's 0.1 s tick:
    /// the range estimate is a coarse launch gate (called for every missile × contact every
    /// tick by the pilot), so it trades a little accuracy for speed. The energy model is the
    /// same as the live flight (<see cref="StepSpeed"/>); only the step size differs.
    /// </summary>
    private const double RangeDt = 0.5;

    /// <summary>
    /// The representative evade reflex (s): the delay between a missile-approach warning and
    /// the target's defensive break. The T1.4 reaction gate holds the Evade decision for 25%
    /// of the skill-scaled reaction time (0.25–0.75 s); the envelope uses the median of that
    /// range (a typical, mid-skill pilot) as a coarse, honest model parameter — the launcher
    /// does not know the target's skill. The launch envelope models the reflex honestly: the
    /// target flies straight on its current heading during it, then breaks to flee radially at
    /// its full speed. A shot whose fly-out is shorter than the reflex is effectively
    /// unavoidable (the missile arrives before the target can break); a longer one lets the
    /// target break away.
    /// </summary>
    public const double EvadeReactionTime = 0.5;

    /// <summary>
    /// Integrate the missile's energy model over a straight flight following a constant
    /// flight-path angle, and return the total path distance covered (<c>range</c>) and the
    /// maximum net gap closed on a radially-fleeing target (<c>maxClosure</c>). This is the
    /// physical range estimate that underpins the launch envelope (T2.1b): it is integrated
    /// from the same energy model that steps the live missile (<see cref="StepSpeed"/>), so
    /// the envelope and the flight agree. The flight starts at <paramref name="launchAltitude"/>
    /// with <paramref name="launchSpeed"/> (the missile inherits the launcher's velocity; the
    /// speed is capped at the peak, <c>max(Type.Speed, launchSpeed)</c> — the same cap the
    /// live flight uses) and follows <paramref name="pathAngle"/> (0 = level, positive =
    /// climbing); the gravity term accounts for the energy cost of climbing.
    ///
    /// <para>The altitude is integrated along the path (T4.1a): the drag is evaluated at the
    /// current altitude, so a climbing shot flies into thinner air (less drag, more range)
    /// while a diving one flies into denser air. This mirrors the live flight, which also
    /// evaluates drag at the missile's current altitude — the gate and the fly-out see the
    /// same atmosphere. The gravity cost of climbing to a higher target still dominates the
    /// density gain, so the range decreases with target altitude as before.</para>
    ///
    /// <para>The flight ends when the missile runs out of energy (propellant exhausted and
    /// speed below the floor) or the time-of-flight cap is reached.</para>
    /// </summary>
    private static (double range, double maxClosure) IntegrateFlight(
        MissileType t, double launchAltitude, double launchSpeed, double pathAngle,
        double targetRadialSpeed, double targetSpeed, double reactionTime, Weather weather)
    {
        var dt = RangeDt;
        var v = Math.Max(1.0, launchSpeed);
        var z = launchAltitude;
        var dist = 0.0;
        var age = 0.0;
        var maxClosure = 0.0;
        var sinGamma = Math.Sin(pathAngle);
        var cap = Math.Max(t.Speed, launchSpeed); // the peak (the gate and the fly-out share the same cap)
        while (age < MaxTimeOfFlight)
        {
            var mass = MassAt(t, age);
            var thrust = ThrustAt(t, age);
            var drag = Drag(t, v, z, age, weather, loadFactor: 1.0); // straight flight (1 g), current altitude
            var dvDt = (thrust - drag) / mass - FlightModel.G * sinGamma;
            v = MathUtil.Clamp(v + dvDt * dt, 0.0, cap);
            z = Math.Max(0.0, z + v * sinGamma * dt); // T4.1a: integrate the altitude (density follows)
            dist += v * dt;
            age += dt;
            // The net gap closed on the target: the missile's path distance minus the
            // distance the target has gained (T1.4 evade reflex). The target flies straight
            // on its current heading (its present radial speed) during the reflex, then
            // breaks to flee radially at its full speed. A shot whose fly-out is shorter than
            // the reflex closes the full gap (unavoidable); a longer one lets the target break
            // away. A target already fleeing radially (targetRadialSpeed == targetSpeed, a
            // tail-chase) keeps running, so the reflex is a no-op and this reduces to the
            // straight-fleeing model.
            var targetGained = targetRadialSpeed * Math.Min(age, reactionTime)
                             + targetSpeed * Math.Max(0.0, age - reactionTime);
            var closure = dist - targetGained;
            if (closure > maxClosure) maxClosure = closure;
            if (PropellantExhausted(t, age) && v < SpeedFloor) break;
        }
        return (dist, maxClosure);
    }

    /// <summary>
    /// Iterate the flight-path angle to convergence: the angle to a target at
    /// <paramref name="targetAltitude"/> depends on the range (the geometry), which is what
    /// the integration solves for, so a few damped iterations are needed. Returns the
    /// converged (range, maxClosure).
    /// </summary>
    private static (double range, double maxClosure) IterateFlight(
        MissileType t, double launchAltitude, double launchSpeed, double targetAltitude,
        double targetRadialSpeed, double targetSpeed, double reactionTime, Weather weather)
    {
        var radial = Math.Max(0.0, targetRadialSpeed);
        var (range, maxClosure) = IntegrateFlight(t, launchAltitude, launchSpeed, 0.0, radial, targetSpeed, reactionTime, weather);
        // A few damped iterations (the map is a contraction, so this converges fast): the
        // path angle to the target depends on the range, which is what the integration
        // solves for. Kept small — the range estimate is a coarse gate called often.
        for (var i = 0; i < 4; i++)
        {
            var pathAngle = Math.Atan2(targetAltitude - launchAltitude, Math.Max(1.0, range));
            var (r, c) = IntegrateFlight(t, launchAltitude, launchSpeed, pathAngle, radial, targetSpeed, reactionTime, weather);
            var next = 0.5 * range + 0.5 * r; // damped (the map is a contraction)
            if (Math.Abs(next - range) < 1.0) return (next, c);
            range = next;
            maxClosure = c;
        }
        return (range, maxClosure);
    }

    /// <summary>
    /// The maximum range (m) a missile of type <paramref name="t"/> can achieve from a launch
    /// at <paramref name="launchAltitude"/> with an initial speed of <paramref name="launchSpeed"/>
    /// (it inherits the launcher's velocity), to a target at <paramref name="targetAltitude"/>.
    /// Integrated from the same energy model that steps the live missile, so the launch
    /// envelope and the flight agree. A higher target altitude (the missile must climb, trading
    /// speed for altitude) reduces the range; a faster launch (more initial energy) increases
    /// it. For a missile without the energy model, returns the scalar
    /// <see cref="MissileType.MaxRange"/> (the legacy constant-speed model).
    /// </summary>
    public static double MaxRange(MissileType t, double launchAltitude, double launchSpeed, double targetAltitude, Weather weather)
    {
        if (!HasEnergyModel(t)) return t.MaxRange;
        // The target params (radial speed, airspeed, reaction time) only affect the no-escape
        // closure, not the missile's own range, so MaxRange passes zeros (a non-fleeing target).
        return IterateFlight(t, launchAltitude, launchSpeed, targetAltitude, 0.0, 0.0, 0.0, weather).range;
    }

    /// <summary>
    /// The no-escape range (m): the maximum range from which a missile of type
    /// <paramref name="t"/> can still close on a target. The target's escape is modeled
    /// honestly (the T1.4 evade reflex): it flies straight on its current heading — its present
    /// radial speed <paramref name="targetRadialSpeed"/> — for <paramref name="reactionTime"/>
    /// seconds after the warning, then breaks to flee radially at its full
    /// <paramref name="targetSpeed"/>. Beyond the no-escape range the missile runs out of
    /// energy before it closes the gap, so the launch is a waste. A target already fleeing
    /// radially (a tail-chase, radial == speed) keeps running, so the reflex is a no-op; a
    /// target that is not fleeing (radial ≤ 0) but moving breaks away after the reflex and
    /// shrinks the range. For a missile without the energy model, returns the legacy estimate
    /// (<c>MaxRange · (1 − radial/Speed)</c>) — the reflex is a feature of the energy model.
    /// </summary>
    public static double NoEscapeRange(MissileType t, double launchAltitude, double launchSpeed, double targetAltitude, double targetRadialSpeed, double targetSpeed, double reactionTime, Weather weather)
    {
        if (!HasEnergyModel(t))
            return t.MaxRange * (1.0 - Math.Max(0.0, targetRadialSpeed) / Math.Max(1.0, t.Speed));
        var (range, maxClosure) = IterateFlight(t, launchAltitude, launchSpeed, targetAltitude, targetRadialSpeed, targetSpeed, reactionTime, weather);
        return Math.Min(range, maxClosure);
    }
}

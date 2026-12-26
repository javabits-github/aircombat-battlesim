using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile energy model (T2.1), extracted from <see cref="MissileKinematics"/> (J2): a
/// boost/sustain/coast model with mass flow, thrust, drag (with a Mach factor), gravity,
/// and an aero-g-limited turn. This replaces the legacy constant-speed model (speed snapped
/// to the design value every tick, a range timer for the end condition) with a physical
/// one: the missile accelerates under thrust, decelerates under drag and gravity, and runs
/// out of energy when its propellant is exhausted and its speed falls below a floor.
///
/// <para><b>Pure and testable.</b> Every method is a static function of its inputs (a
/// <see cref="MissileType"/>, a <see cref="Missile"/>, a <see cref="Weather"/>, and
/// scalars) - no RNG, no hidden state - so it preserves the sim's determinism and can be
/// unit-tested in isolation.</para>
///
/// <para><b>Backward compatible.</b> A <see cref="MissileType"/> without the energy fields
/// (<see cref="HasEnergyModel"/> is false) is not stepped by this model: the weapons system
/// keeps the legacy constant-speed behaviour for it. A missile that declares the fields
/// gets the physical model.</para>
/// </summary>
internal static class MissileAero
{
    /// <summary>
    /// The speed floor (m/s): once the propellant is exhausted, a missile whose speed has
    /// fallen below this is "out of energy" (it can no longer fly effectively and will
    /// stall). This is the physical end condition that replaces the range timer.
    /// </summary>
    public const double SpeedFloor = 120.0;

    /// <summary>
    /// Induced-drag factor (dimensionless): the lift-induced drag coefficient is
    /// <c>K*cl^2</c>. A missile has a low wing aspect ratio, so this is larger than an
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
    /// (<c>LaunchMass - PropellantMass</c>) at burnout and stays there.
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
    /// then constant through the stratosphere. The shared atmosphere lives in
    /// <see cref="FlightModel.SpeedOfSound"/> (T4.2a); this delegate keeps the missile-side
    /// call site and its tests unchanged.
    /// </summary>
    public static double SpeedOfSound(double altitude) => FlightModel.SpeedOfSound(altitude);

    /// <summary>
    /// The wave-drag fraction: the extra drag (as a multiple of <c>Cd0</c>) from the
    /// transonic/supersonic wave drag, shaped like a real slender body's (T4.1a). Zero
    /// below Mach 0.8, it rises through the transonic drag-divergence region to a peak
    /// (2x <c>Cd0</c>) near Mach 1.1, then - the key physical feature - <b>decays</b> back
    /// toward a plateau (1.5x <c>Cd0</c>) as the shock system stabilizes well above Mach 1,
    /// settling there by ~Mach 2.5 and holding. This is what makes a fast missile pay a
    /// real drag penalty near Mach 1 while coasting at a *lower* supersonic drag than the
    /// old curve (which rose to 2x <c>Cd0</c> and held it): a missile that burns off to
    /// Mach 2+ keeps ~half the wave penalty, so it bleeds less speed on a long coast and
    /// is still fast enough to track its target in the terminal phase.
    ///
    /// <para>T4.2a: the shape is the shared
    /// <see cref="FlightModel.WaveDragFraction"/>, anchored on the missile's critical
    /// Mach (0.8 - a slender body diverges later than an aircraft wing); the values are
    /// exactly the T4.1a ones (peak at 1.1, plateau by 2.5).</para>
    /// </summary>
    internal static double WaveDragFraction(double mach) => FlightModel.WaveDragFraction(mach, 0.8);

    // --- Drag ---------------------------------------------------------------------

    /// <summary>
    /// The drag force (N) at a given speed, altitude, age and load factor: the dynamic
    /// pressure times the reference area times the drag coefficient. The coefficient is the
    /// zero-lift drag (scaled by the Mach wave-drag factor) plus the lift-induced drag from
    /// the turn (<c>K*cl^2</c>, with the lift coefficient bounded by <see cref="MissileType.ClMax"/>).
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
        var mass = MassAt(t, age); // the current mass (T4.1a): lighter after burnout -> less induced drag for the same load
        // The lift coefficient for the current load factor, bounded by ClMax (a missile
        // cannot generate more lift than its max coefficient - this is the aero-g limit).
        var cl = Math.Min(t.ClMax, loadFactor * mass * FlightModel.G / Math.Max(1.0, q * t.ReferenceArea));
        var cd = t.Cd0 * (1.0 + WaveDragFraction(mach)) + KInduced * cl * cl;
        return q * t.ReferenceArea * cd;
    }

    // --- Available aero g ---------------------------------------------------------

    /// <summary>
    /// The available aero g (the maximum load factor the missile can sustain, in g) at a
    /// given speed, altitude and age: <c>q*S*ClMax / (m*g_0)</c>. At high altitude (low
    /// dynamic pressure) or low speed this falls below the design <see cref="MissileType.MaxTurnG"/>,
    /// so the missile cannot turn as hard - the physical "F-pole" / energy limit that a real
    /// missile hits. The turn is clamped to <c>min(MaxTurnG, aeroG)</c>. The mass is the
    /// missile's <b>current</b> mass at <paramref name="age"/> (T4.1a): a missile that has
    /// burned its propellant is lighter, so the same dynamic pressure supports more g.
    ///
    /// <para>The result is a load factor in g (not m/s^2): it is compared directly against
    /// <see cref="MissileType.MaxTurnG"/> (also in g), so both sides of the clamp share a
    /// unit. Dividing by <see cref="FlightModel.G"/> is what makes the altitude/speed
    /// falloff actually bind - without it the raw <c>q*S*ClMax/m</c> (m/s^2) numerically
    /// exceeds MaxTurnG almost everywhere and the clamp would be a no-op.</para>
    /// </summary>
    public static double AeroG(MissileType t, double speed, double altitude, double age, Weather weather)
    {
        if (!HasEnergyModel(t)) return t.MaxTurnG; // legacy: the design limit is the only limit
        var rho = FlightModel.AirDensity(altitude, weather.SeaLevelDensity);
        var q = 0.5 * rho * speed * speed;
        var mass = MassAt(t, age); // the current mass (T4.1a): lighter after burnout -> more available g
        return q * t.ReferenceArea * t.ClMax / (mass * FlightModel.G);
    }

    /// <summary>
    /// The maximum <i>sustained</i> load factor (F2): the largest n such that the drag at
    /// that load balances the thrust - the missile analogue of
    /// <see cref="FlightModel.SustainedLoadFactor"/> (T4.2c). Induced drag at load n is
    /// <c>K*(m*g*n)^2/(q*S)</c>, so <c>T = D0 + K*(m*g)^2*n^2/(q*S)</c> ->
    /// <c>n = √(max(0, T-D0)*q*S/(K*(m*g)^2))</c>, capped by the design limit and floored
    /// at 1g - the same floor and rationale as the aircraft's (below the thrust-drag
    /// equilibrium the "sustained" limit degenerates to the low-authority regime).
    ///
    /// <para><b>The energy-aware turn budget.</b> The aero-g limit is an <i>instantaneous</i>
    /// ceiling (the air can support this much lift this instant); it says nothing about
    /// whether the missile can <i>pay</i> for a sustained turn - induced drag scales with
    /// n^2, so a commitment flown at the limit bleeds speed at hundreds of m/s^2 (F2's
    /// measured beam failure: a 90° commit cost 1372 -> 124 m/s and expired 7 km short).
    /// The sustained limit is what the guidance can afford: boost - the motor pays for a
    /// hard turn (the design cap binds); sustain - the budget is what the thrust balances,
    /// so the missile holds speed while it commits; coast - thrust is gone and the 1g
    /// floor binds, and the kinetic reserve is spent by the terminal dash (a short burst
    /// the instantaneous aero-g cap governs) instead of a sustained midcourse commitment
    /// that would bleed the missile out. The mass is the current mass (T4.1a), the thrust
    /// the phase thrust (<see cref="ThrustAt"/>), the zero-lift drag the same
    /// <see cref="Drag"/> shape the integration uses (at load 0).</para>
    ///
    /// <para><b>TVC boost-phase course adjustments.</b> A type with
    /// <see cref="MissileType.ThrustVectoring"/> does not subtract zero-lift drag from the
    /// boost-phase turn budget: vectoring steers the motor's thrust, so the course correction
    /// does not pay the aerodynamic zero-lift drag penalty. Sustain and coast retain the
    /// thrust-drag balance, and <see cref="StepSpeed"/> retains its physical drag integration;
    /// this exclusion is deliberately limited to the steering budget.</para>
    /// </summary>
    public static double SustainedLoadFactor(MissileType t, double speed, double altitude, double age, Weather weather)
    {
        if (!HasEnergyModel(t)) return t.MaxTurnG; // legacy: the design limit is the only limit
        var v = Math.Max(1.0, speed);
        var rho = FlightModel.AirDensity(altitude, weather.SeaLevelDensity);
        var qS = 0.5 * rho * v * v * t.ReferenceArea;
        var drag0 = t.ThrustVectoring && age < t.BoostTime
            ? 0.0
            : Drag(t, v, altitude, age, weather, 0.0); // zero-lift drag (D0), except TVC boost
        var thrust = ThrustAt(t, age);
        var mass = MassAt(t, age);
        var n = Math.Sqrt(Math.Max(0.0, thrust - drag0) * qS / (KInduced * mass * mass * FlightModel.G * FlightModel.G));
        return Math.Min(t.MaxTurnG, Math.Max(1.0, n));
    }

    // --- Speed integration --------------------------------------------------------

    /// <summary>
    /// Step the missile's speed by one physics step: integrate the energy equation
    /// <c>dv/dt = (T - D)/m - g*sin(γ)</c> (thrust minus drag minus the gravity component
    /// along the flight path) and cap the result at the missile's peak speed. The velocity
    /// direction is preserved (the turn is set by <c>Steer</c>); only the magnitude changes.
    /// A no-op for a missile without the energy model (the legacy constant-speed model).
    ///
    /// <para>The speed cap is the missile's peak speed: <c>max(Type.Speed, LaunchSpeed)</c>.
    /// An air-launched missile inherits the launcher's velocity and its motor boosts it to
    /// the design max, so its peak is the launch speed when that exceeds the design max
    /// (a fast launcher) - it then decays under drag from that peak. A missile launched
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
    /// that replaces the legacy range timer - a missile that still has propellant (or is
    /// still flying fast) is not exhausted, even if it has flown a long way.
    /// </summary>
    public static bool IsExhausted(Missile m)
    {
        var t = m.Type;
        if (!HasEnergyModel(t)) return false; // legacy: the weapons system uses the MaxRange timer
        return PropellantExhausted(t, m.Age) && m.Speed < SpeedFloor;
    }
}

using System.Collections.Concurrent;
using System.Threading;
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
///
/// <para><b>The no-escape memo (T4.1b).</b> <see cref="NoEscapeRange"/> is a process-wide
/// cache keyed on quantized geometry: the integration runs on the canonical inputs of the
/// geometry class, so every value is a pure function of its key. The cache is therefore a
/// pure performance optimization — it never changes what a caller would compute — and the
/// sim's determinism is independent of which caller (in which battle, on which thread)
/// computed a class first.</para>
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
    /// then constant through the stratosphere. The shared atmosphere lives in
    /// <see cref="FlightModel.SpeedOfSound"/> (T4.2a); this delegate keeps the missile-side
    /// call site and its tests unchanged.
    /// </summary>
    public static double SpeedOfSound(double altitude) => FlightModel.SpeedOfSound(altitude);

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
    ///
    /// <para>T4.2a: the shape is the shared
    /// <see cref="FlightModel.WaveDragFraction"/>, anchored on the missile's critical
    /// Mach (0.8 — a slender body diverges later than an aircraft wing); the values are
    /// exactly the T4.1a ones (peak at 1.1, plateau by 2.5).</para>
    /// </summary>
    internal static double WaveDragFraction(double mach) => FlightModel.WaveDragFraction(mach, 0.8);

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
    /// target flies straight on its current velocity during it, then runs the live evade
    /// profile — a beam break or a cold turn away from the missile (the two-body
    /// <see cref="Intercept"/>); the legacy (non-energy) path uses the older radial-flee
    /// approximation. A shot whose fly-out is shorter than the reflex is effectively
    /// unavoidable (the missile arrives before the target can break); a longer one lets the
    /// target break away.
    /// </summary>
    public const double EvadeReactionTime = 0.5;

    // --- Defender model (T4.1b) -----------------------------------------------------

    /// <summary>
    /// The representative sustained G limit of the target airframe (g): the launcher does
    /// not know the target's airframe (honest sensing), so the gate assumes a typical
    /// fighter (a sustained 7 g; the F-16's maxG is 9.0, older airframes less) — a lumped
    /// model parameter, like <see cref="EvadeReactionTime"/>.
    /// </summary>
    public const double DefenderMaxG = 7.0;

    /// <summary>
    /// The representative defender's turn rate (rad/s) at a given speed: the sim's own
    /// instantaneous-turn formula (<c>Aircraft.InstantaneousTurnRate</c>) with the
    /// representative G limit — a transient bank beyond the sustained limit, capped at the
    /// 13 g structural ceiling. This is the turn rate the live <c>DoEvade</c> F-pole check
    /// compares against the missile's, so the gate's break-vs-dive decision mirrors the
    /// live defender's.
    /// </summary>
    public static double DefenderTurnRate(double speed)
    {
        var v = Math.Max(1.0, speed);
        var hardG = Math.Min(DefenderMaxG * 1.8, 13.0);
        var hardBank = Math.Acos(1.0 / Math.Max(1.01, hardG));
        return FlightModel.G * Math.Tan(hardBank) / v;
    }

    /// <summary>
    /// The break's climb command (m/s): mirrors the live <c>BreakAway</c> law — a shallow
    /// dive (−80 m/s) above the break-altitude threshold, a climb (+80 m/s) below it. The
    /// live break spends energy to buy separation, and a low break climbs out instead of
    /// diving into the deck.
    /// </summary>
    private const double BreakClimb = 80.0;

    /// <summary>
    /// The altitude (m) at which the live break switches from a dive to a climb
    /// (<c>ManeuverKind.Break => BreakAway(a, s, 0, a.Altitude > 3_000 ? -80 : +80)</c>).
    /// </summary>
    private const double BreakClimbAltitude = 3_000.0;

    /// <summary>
    /// The F-pole extension's dive command (m/s): mirrors the live <c>YoYo</c> law (the
    /// UnloadedExtension/LowYoYo profile: a wings-level dive at the pilot's full climb
    /// command, <c>MaxClimb</c> = 150 m/s) — when the defender cannot out-turn the
    /// missile, a turning maneuver is futile; it trades altitude for the speed to out-run
    /// it.
    /// </summary>
    private const double ExtensionClimb = 150.0;

    /// <summary>
    /// The combat-altitude floor (m): the live <c>ApplyCombatAltitudeHold</c> forces a
    /// climbing command on any evading jet below the squadron's combat altitude
    /// (<c>Squadron.DefaultCombatAltitude</c> = 5 km), so a low defender flies level — it
    /// cannot sustain a dive (a measured live profile at 1 km is level flight, not a dive).
    /// The gate mirrors it with a flat floor: below it, the defender's vertical command is
    /// suppressed to level flight.
    /// </summary>
    private const double CombatAltitudeFloor = 5_000.0;

    /// <summary>
    /// The representative afterburner acceleration (m/s²): every live evade branch lights
    /// the afterburner, and the measured live profile gains ~300 → 500 m/s in ~28 s
    /// (≈7 m/s² net of drag). The gate applies a constant representative net acceleration
    /// (the gravity term of the dive is subsumed in the measured net).
    /// </summary>
    private const double DefenderAccel = 7.0;

    /// <summary>
    /// The representative fighter's afterburner max speed (m/s): the cap on the defender's
    /// afterburner acceleration — a typical modern fighter's flat-out speed (F-16 ≈ 650,
    /// MiG-29 ≈ 658, Su-27 ≈ 700). A defender that enters faster than this is capped at
    /// its own speed (it cannot accelerate beyond its airframe's limit).
    /// </summary>
    private const double DefenderMaxSpeed = 650.0;

    /// <summary>
    /// The duration (s) of the defensive break: the live evade's safety cap
    /// (<c>Maneuvers.Duration(Break)</c> = 3 s; the closed-loop BFM usually ends it
    /// earlier, on its exit condition). After it, the live pilot keeps breaking away from
    /// the missile at full throttle (the <c>DoEvade</c> fallback) — the escape phase. The
    /// F-pole extension is sustained instead (the live BFM re-selects it each tick while
    /// the F-pole holds), so it has no phase change.
    /// </summary>
    private const double BreakDuration = 3.0;

    /// <summary>
    /// The duration (s) of the defensive notch against a <b>radar-guided</b> missile
    /// (T4.3(d)): the live evade's notch safety cap (<c>Maneuvers.Duration(Notch)</c>
    /// = 6 s). The gate's defender notches a radar missile first — holding the beam
    /// (the live <c>Notch</c> law: level, perpendicular to the line of sight) — because
    /// the live pilot now does: the notch collapses the radial velocity the PN seeker
    /// needs, so a gate defender that kept breaking instead would bless shots the
    /// fly-out defeats. After the cap the defender keeps breaking directly away (the
    /// same <c>DoEvade</c> escape phase as the break profile). An IR missile keeps the
    /// plain beam break: a heat seeker is not a Doppler seeker.
    /// </summary>
    private const double NotchDuration = 6.0;

    /// <summary>
    /// The guidance acceleration-lead time (s) of the gate's two-body mirror: the target's
    /// turn acceleration is extrapolated for at most this long, so a turning target's
    /// acceleration cannot aim the missile kilometres off against a steady one. (The live
    /// fly-out no longer has an equivalent — T4.3(a) moved it to proportional navigation,
    /// which reads the LOS rate directly; the gate keeps the coarser lead-point predictor
    /// as a launch filter.)
    /// </summary>
    private const double AccLeadTime = 5.0;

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
            // distance the target has gained (T1.4 evade reflex). This is the *legacy*
            // (non-energy) radial approximation: the target flies straight on its current
            // heading during the reflex, then flees radially at its full speed. The
            // energy-model gate (<see cref="Intercept"/>) supersedes it with the live
            // beam-break/cold-turn profile. A shot whose fly-out is shorter than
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
    /// <paramref name="t"/> can still intercept the target. The target's escape is modeled
    /// as a full two-body problem (T4.1b): it flies straight on its current velocity
    /// (<paramref name="targetVel"/>) during the evade reflex (the T1.4
    /// <paramref name="reactionTime"/>), then runs the live <c>DoEvade</c> profile — a
    /// break to the beam with a shallow dive (the <c>BreakAway</c> law), or, if it cannot
    /// out-turn the missile (the DoEvade F-pole check), it turns cold — directly away from
    /// the missile (the live <c>DoEvade</c> fallback, <c>away = HeadingOf(a.Pos − threatPos)</c>)
    /// — with a full-rate dive (the <c>YoYo</c> law) and the afterburner — so its radial
    /// escape is not the whole story. The missile flies the *same* model it will fly live:
    /// the <c>Steer</c> guidance law (a lead point on the target's predicted position, the
    /// turn capped by the aero-g limit, the load factor feeding the induced drag) stepped
    /// by <see cref="StepSpeed"/>, from the live missile's initial state
    /// (<paramref name="launchPos"/> + <paramref name="launchVel"/> — the gate and the
    /// fly-out agree). Beyond the no-escape range the missile runs out of energy before it
    /// closes within the proximity-fuze radius, so the launch is a waste.
    ///
    /// <para>The estimate is memoized per (missile type, geometry class): the gate runs
    /// for every missile × contact every tick, and the two-body integration is a coarse
    /// launch gate, not a fire-control solution. The integration runs on the *canonical*
    /// inputs of the geometry class (<see cref="CanonicalInputs"/>), so the cached value is
    /// a pure function of the key (<see cref="NoEscapeKey"/>): every caller — in this
    /// battle or any other, on any thread — gets exactly the value that class defines, and
    /// the sim's determinism never depends on which caller computed a class first. The
    /// canonical geometry is a level engagement (a flat line of sight, a level defender at
    /// the class's aspect angle) — the live-vs-gate measurement's cases; the altitude
    /// differential and a target's vertical component are coarseness the gate deliberately
    /// absorbs.</para>
    ///
    /// <para>For a missile without the energy model, returns the legacy estimate
    /// (<c>MaxRange · (1 − radial/Speed)</c>) — the reflex and the break are features of
    /// the energy model.</para>
    /// </summary>
    public static double NoEscapeRange(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
    {
        var toTarget = targetPos - launchPos;
        var dist = Math.Max(1.0, toTarget.Length);
        var los = toTarget / dist;
        var radial = Math.Max(0.0, Vec3.Dot(targetVel, los));
        if (!HasEnergyModel(t))
            return t.MaxRange * (1.0 - radial / Math.Max(1.0, t.Speed));

        var key = new NoEscapeKey
        {
            TypeHash = TypeHash(t),
            LaunchAlt = (int)(launchPos.Z / AltBand),
            Aspect = (int)(RadialAspect(targetVel, los) / AspectBand),
            LaunchAspect = (int)(LaunchAspectOf(launchVel, los) / LaunchAspectBand),
            LaunchSpeed = (int)(launchVel.Length / SpeedBand),
            TargetSpeed = (int)(targetVel.Length / SpeedBand),
            IsStationary = targetVel.Length < 1.0,
            Density = (int)(weather.SeaLevelDensity / DensityBand),
            Reaction = (int)(reactionTime / ReactionBand), // the reflex length is an input, so it keys the cache
        };

        var memo = _noEscapeMemo;
        if (memo.TryGetValue(key, out var cached)) return cached;

        // The integration runs on the canonical inputs of the geometry class (a pure
        // function of the key's bands), so a duplicate computation by a concurrent caller
        // produces the same value: the cache is a pure performance optimization, and the
        // sim's determinism never depends on which caller computed a class first.
        var canon = CanonicalInputs(key);
        var result = SearchNoEscape(t, canon.launchPos, canon.launchVel, canon.targetPos, canon.targetVel, canon.reactionTime, canon.weather);

        if (memo.Count >= NoEscapeMemoCap) memo.Clear(); // a cold cache only costs recomputation
        memo.GetOrAdd(key, result);
        return result;
    }

    /// <summary>
    /// The radial aspect (rad): the angle between the target's velocity and the line of
    /// sight (0 = fleeing radially, π/2 = crossing, π = head-on). The full angle — not
    /// just the radial component — is what the defender model needs (T4.1b).
    /// </summary>
    private static double RadialAspect(Vec3 targetVel, Vec3 los)
    {
        var speed = targetVel.Length;
        if (speed < 1.0) return 0.0; // a stationary target has no aspect
        return AngleBetween(targetVel / speed, los);
    }

    /// <summary>
    /// The no-escape range (m) from a coarse search: the maximum range on the launch line
    /// of sight from which <see cref="Intercept"/> succeeds. The geometry (the aspect and
    /// the altitudes) is held on the line of sight, so the search is one-dimensional. The
    /// scan is coarse on purpose — the estimate is a launch gate — and the result is
    /// memoized by the caller per geometry class (the search runs on the class's canonical
    /// inputs, <see cref="CanonicalInputs"/>, so it is a pure function of the key).
    /// </summary>
    private static double SearchNoEscape(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
    {
        var toTarget = targetPos - launchPos;
        var dist0 = Math.Max(1.0, toTarget.Length);
        var los = toTarget / dist0;
        // The search domain is the missile's physical range (the integrated max range — a
        // turning flight covers no more ground than the straight one, so it is a safe
        // upper bound). The design LaunchRange is a separate gate constraint the caller
        // applies, so NoEscapeRange keeps its pre-T4.1b semantics (the caller's
        // min(LaunchRange, noEscape) is unchanged).
        var cap = Math.Max(1.0, MaxRange(t, launchPos.Z, Math.Max(1.0, launchVel.Length), targetPos.Z, weather));

        // The scan includes r = 0 (a degenerate intercept: the target is on our head) so
        // the search always has a lower bound. This matters for a target that can out-turn
        // the missile (the F-pole "break is effective" case): the intercept only succeeds
        // at close range (the missile wins the race before the break completes), and the
        // no-escape range is that close-range boundary — not a far one.
        const int n = 8;
        var best = 0.0;
        var bestIdx = -1;
        for (var i = 0; i <= n; i++)
        {
            var r = cap * i / n;
            if (Intercept(t, launchPos, launchVel, launchPos + los * r, targetVel, reactionTime, weather))
            {
                best = r;
                bestIdx = i;
            }
        }
        // A few bisection steps between the last hit and the first miss (robust to the
        // coarse scan's non-monotonic wiggles: it refines the found boundary, not a root).
        if (bestIdx is >= 0 and < n)
        {
            var lo = cap * bestIdx / n;
            var hi = cap * (bestIdx + 1) / n;
            for (var i = 0; i < 3; i++)
            {
                var mid = 0.5 * (lo + hi);
                if (Intercept(t, launchPos, launchVel, launchPos + los * mid, targetVel, reactionTime, weather))
                    lo = mid;
                else
                    hi = mid;
            }
            best = 0.5 * (lo + hi);
        }
        return best;
    }

    /// <summary>
    /// One sample of the gate's defender model (B1 measurement scaffolding): the age (s),
    /// position, speed (m/s), and commanded vertical velocity (m/s) of the two-body
    /// defender at one integration step. <see cref="Intercept"/> records them only when a
    /// trace list is supplied — the gate-vs-live defender cross-check observes the policy
    /// the gate models against the live pilot's; the simulation never traces, so the
    /// gate's behaviour (and the golden) is unchanged.
    /// </summary>
    internal readonly record struct DefenderSample(double Age, Vec3 Pos, double Speed, double ClimbCmd);

    /// <summary>
    /// The two-body intercept check (T4.1b): does a missile of type <paramref name="t"/>,
    /// launched from <paramref name="launchPos"/> with <paramref name="launchVel"/>, get
    /// its proximity fuze to fire before it runs out of energy? The target runs the
    /// representative defensive sequence (the live <c>DoEvade</c> profile, measured against
    /// the live sim): straight on its current velocity during the evade reflex, then —
    /// depending on the F-pole check (can it out-turn the missile?) — either a beam phase
    /// (T4.3(d): a <b>notch</b> — the beam held level for the <c>Notch</c> safety cap —
    /// against a radar-guided missile, the live <c>Notch</c> law; the plain
    /// <c>BreakAway</c> beam break with a shallow dive against an IR one), or — if it
    /// cannot out-turn the missile — turns cold directly away from it (the live
    /// <c>DoEvade</c> fallback), a full-rate dive (the live <c>YoYo</c> law) and the
    /// afterburner, trading altitude for the speed to out-run it. Both are suppressed
    /// to level flight below the combat-altitude floor (the live
    /// <c>ApplyCombatAltitudeHold</c>) and capped at the representative max speed; the
    /// beam phase is time-limited (the <c>Break</c>/<c>Notch</c> safety caps), after
    /// which the pilot keeps breaking directly away from the missile (the <c>DoEvade</c>
    /// fallback). The missile flies the gate's coarser lead-point predictor (the
    /// T4.3(a) boundary — the live fly-out's proportional navigation is not mirrored
    /// here: the gate is a launch filter, not the fly-out) and is stepped by the same
    /// energy model (<see cref="StepSpeed"/>).
    ///
    /// <para>The kill test is the live <b>swept</b> proximity fuze: each step compares the
    /// missile's path segment against the target's swept path (the four endpoint-to-segment
    /// distances, as in <c>WeaponsSystem.StepMissiles</c>) and fires at the proximity fuse
    /// radius. The sweep is what makes the coarse step tunnel-safe — a missile at 850 m/s
    /// moves ~200 m per step, far more than the fuse radius, so an endpoint-only gap test
    /// would jump straight over it. A missile that hits the ground is destroyed, as in the
    /// live sim — but the gate has no map access, so the ground is the flat <c>z = 0</c>
    /// datum rather than <c>Terrain.HeightAt</c>. On a real-elevation map the gate can
    /// therefore bless a shot whose flight the live sim would fly into a ridge; that is a
    /// deliberate coarseness (the gate is a launch filter, not a fire-control solution),
    /// and the canonical validation maps are flat.</para>
    /// </summary>
    internal static bool Intercept(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather, List<DefenderSample>? defenderTrace = null)
    {
        var up = new Vec3(0, 0, 1);
        var toT0 = targetPos - launchPos;
        var los = toT0 / Math.Max(1.0, toT0.Length);
        var fuseRadius = t.Proximity; // the same fuze boundary the live hit test uses

        // --- Missile state: the live missile's initial state (the gate and the fly-out agree) ---
        var v = Math.Max(1.0, launchVel.Length);
        var cap = Math.Max(t.Speed, v); // the same peak the live flight uses
        var mPos = launchPos;
        var mDir = v > 1e-9 ? launchVel / v : up;
        var age = 0.0;

        // --- Target state: the representative defender (the live DoEvade profile) ---
        var tSpeed0 = Math.Max(1e-9, targetVel.Length);
        var tSpeed = tSpeed0;
        var tPos = targetPos;
        var tDir = tSpeed0 > 1.0 ? targetVel / tSpeed0 : Vec3.Zero; // a stationary target has no break
        // The F-pole (the live DoEvade check): can the defender out-turn the missile?
        // The missile's turn rate is evaluated at its design cruise speed, not the
        // inherited launch speed: the live MAW converges on the true (boosted) speed, and
        // the turn rate rises with speed (the aero-g grows with v², faster than the 1/v
        // falloff), so the cruise state is the binding one. The launch mass (age 0) is
        // the heaviest — the conservative side of the aero-g.
        var missileTurn = Math.Min(t.MaxTurnG, AeroG(t, t.Speed, launchPos.Z, 0.0, weather)) * FlightModel.G / Math.Max(1.0, t.Speed);
        var defenderTurn = DefenderTurnRate(tSpeed);
        var canOutTurn = tSpeed0 > 1.0 && defenderTurn > missileTurn;
        // The break destination: the beam (the tangential component, perpendicular to the
        // line of sight) — a pure radial flyer (a tail-chase) gets the deterministic side
        // beam. The live break turns away from the missile; for a target whose velocity is
        // mostly tangential (a crossing) the two agree, and for a radial flyer against an
        // agile missile the F-pole branch (the extension) applies anyway.
        var tTan = targetVel - los * Vec3.Dot(targetVel, los);
        var beam = tTan.Length > 1.0 ? tTan.Normalized : BeamSide(los);
        // The live evade is a time-limited maneuver (the Break's safety cap), after which
        // the pilot keeps breaking away from the missile at full throttle (the DoEvade
        // fallback) — the escape phase. T4.3(d): a radar-guided missile is *notched*
        // first — the defender holds the beam (the live Notch law) for the notch's safety
        // cap before the same escape phase — so the gate's defender shows the same phase
        // (otherwise it would bless shots the fly-out defeats). The F-pole extension is
        // sustained instead (the live BFM re-selects it each tick while the F-pole holds),
        // so it has no phase.
        var breakEnd = reactionTime + BreakDuration;
        var notchEnd = reactionTime + NotchDuration;
        // The afterburner cap: the representative max speed, or the entry speed if the
        // defender is already faster than the representative airframe.
        var tSpeedCap = Math.Max(tSpeed0, DefenderMaxSpeed);

        var tVel = tDir * tSpeed;
        var lastDist = Math.Max(1.0, (targetPos - launchPos).Length);
        while (age < MaxTimeOfFlight)
        {
            // The step size: the live dt while the missile is boosting, or is within
            // <see cref="CoastAccuracyRange"/> of the target (where the swept fuze needs
            // accuracy); the coarser coast step once it is burning off and far away (a
            // kill is impossible that far out — see <see cref="CoastDt"/>).
            var dt = PropellantExhausted(t, age) && lastDist > CoastAccuracyRange ? CoastDt : InterceptDt;
            var tVelOld = tVel;
            var tPosPrev = tPos; // for the swept fuze
            // --- Target step: the reflex, then the break/extension, then the escape ---
            if (tSpeed0 > 1.0)
            {
                var climbCmd = 0.0; // the reflex: straight and level (no vertical command)
                if (age >= reactionTime)
                {
                    defenderTurn = DefenderTurnRate(tSpeed); // the turn rate follows the (gaining) speed
                    // The vertical command (the live BFM's climb command, m/s): the notch
                    // phase is level (the live Notch law — an aspect maneuver, not an
                    // energy trade); the break is a shallow dive above its threshold (a
                    // climb below it); the F-pole extension is a full-rate dive. All are
                    // suppressed to level flight below the combat-altitude floor (the live
                    // ApplyCombatAltitudeHold).
                    climbCmd = canOutTurn
                        ? (t.IsRadarGuided && age < notchEnd ? 0.0 // the notch phase: level
                           : tPos.Z > BreakClimbAltitude ? -BreakClimb : BreakClimb)
                        : -ExtensionClimb;
                    if (tPos.Z < CombatAltitudeFloor) climbCmd = 0.0;
                    var climb = Math.Asin(MathUtil.Clamp(climbCmd / Math.Max(1.0, tSpeed), -1.0, 1.0));
                    // The heading: notch/break toward the beam (the DoEvade out-turn case),
                    // then turn cold; or, when the defender cannot out-turn the missile,
                    // turn cold directly — directly away from the missile. The unloaded
                    // extension is a *running* dive (the live DoEvade fallback turns away
                    // from the threat: `away = HeadingOf(a.Pos - threatPos)`), not a dive
                    // along the current heading. A head-on target that keeps its heading
                    // is not escaping at all — treating that as the extension is what let
                    // the gate bless 40–80 km shots that expired short (the defender was
                    // modeled flying *into* the missile, so its escape cost nothing).
                    // T4.3(d): a radar-guided missile gets the longer notch phase (the beam
                    // held until the notch cap), an IR missile the plain break phase.
                    var away = (tPos - mPos).Normalized;
                    var beamPhaseEnd = t.IsRadarGuided ? notchEnd : breakEnd;
                    var baseDir = canOutTurn
                        ? (age < beamPhaseEnd ? beam : away)
                        : away;
                    var dest = WithClimb(baseDir, climb);
                    var angle = AngleBetween(tDir, dest);
                    if (angle > 1e-6)
                        tDir = Slerp(tDir, dest, Math.Min(1.0, defenderTurn * dt / angle), angle);
                    // The afterburner (every live evade branch lights it): a representative
                    // net acceleration toward the representative max speed.
                    tSpeed = Math.Min(tSpeedCap, tSpeed + DefenderAccel * dt);
                }
                tPos = tPos + tDir * (tSpeed * dt);
                if (tPos.Z < 0.0) // the ground: a pilot levels off, not into the terrain
                {
                    tPos = tPos - up * tPos.Z;
                    tDir = LevelOut(tDir);
                }
                tVel = tDir * tSpeed;
                defenderTrace?.Add(new DefenderSample(age, tPos, tSpeed, climbCmd)); // B1 measurement scaffolding
            }
            // The target's acceleration (the finite difference of its velocity) — the
            // deterministic stand-in for the live (noisy) acceleration estimate: zero on
            // the reflex (straight, constant speed), centripetal plus the dive gain during
            // the break, zero again once the break is complete.
            var turnAcc = (tVel - tVelOld) / dt;

            // --- Missile step: the live Steer guidance law ---
            var toT = tPos - mPos;
            var dist = Math.Max(1.0, toT.Length);
            // The time-to-go uses the closing speed (the live S2 fix), floored at half the
            // missile speed so a crossed-behind target still yields a finite tGo.
            var closing = v - Vec3.Dot(tVel, toT / dist);
            var tGo = dist / Math.Max(1.0, closing < v * 0.5 ? v : closing);
            var tAcc = Math.Min(tGo, AccLeadTime);
            var predicted = tPos + tVel * tGo + turnAcc * (tAcc * tAcc * 0.5);
            var wanted = (predicted - mPos).Normalized;
            var cosA = MathUtil.Clamp(Vec3.Dot(mDir, wanted), -1, 1);
            var angleM = Math.Acos(cosA);
            var maxG = Math.Min(t.MaxTurnG, AeroG(t, v, mPos.Z, age, weather));
            double loadFactor;
            if (angleM < 1e-6)
            {
                mDir = wanted;
                loadFactor = 1.0; // flying straight
            }
            else
            {
                var maxOmega = maxG * FlightModel.G / Math.Max(1.0, v);
                var f = Math.Min(1.0, maxOmega * dt / angleM);
                mDir = Slerp(mDir, wanted, f, angleM);
                loadFactor = Math.Min(maxG, (f * angleM / dt) * v / FlightModel.G);
            }

            // --- Missile step: the live StepSpeed energy model ---
            var mPosPrev = mPos; // for the swept fuze
            var mass = MassAt(t, age);
            var thrust = ThrustAt(t, age);
            var drag = Drag(t, v, mPos.Z, age, weather, loadFactor);
            var gamma = Math.Asin(MathUtil.Clamp(mDir.Z, -1, 1));
            v = MathUtil.Clamp(v + ((thrust - drag) / mass - FlightModel.G * Math.Sin(gamma)) * dt, 0.0, cap);
            mPos = mPos + mDir * (v * dt);
            lastDist = Math.Max(1.0, (tPos - mPos).Length); // for the next step's dt

            // Terrain: the live missile is destroyed on ground contact (a flat z = 0
            // ground — the gate has no map access). A missile that hits the ground
            // cannot fire its fuze, whatever the geometry.
            if (mPos.Z < 0.0) return false;

            // --- Kill test: the live swept proximity fuze (tunnel-safe) ---
            var fuseDist = Math.Min(
                Math.Min(PointToSegment(tPosPrev, mPosPrev, mPos), PointToSegment(tPos, mPosPrev, mPos)),
                Math.Min(PointToSegment(mPosPrev, tPosPrev, tPos), PointToSegment(mPos, tPosPrev, tPos)));
            if (fuseDist < fuseRadius) return true; // the live fuze would fire

            age += dt;
            // Early exit: a coasting missile can never close on a target that is receding
            // faster than the missile's *whole* speed. The closing rate is the missile
            // speed minus the target's radial recede speed; once the radial recede speed
            // reaches v, the gap cannot shrink, however the missile turns. (An earlier
            // test used the raw dot product, which also broke on a crossing target — dot
            // ≈ 0, still closing at ~v — and truncated legitimate intercepts.) With no
            // thrust the missile's speed only decays (drag; the gravity term
            // re-accelerates only a diving missile, which the mDir check excludes — such
            // a missile hits the flat ground soon anyway), while the target's speed only
            // grows (the afterburner), so the test is sound. This stops the integration as
            // soon as the outcome is decided instead of burning the 300 s cap: a coasting
            // missile decays from its boost speed to the floor in minutes (drag falls
            // with v²).
            var radialRecede = Vec3.Dot(tVel, (tPos - mPos).Normalized);
            if (PropellantExhausted(t, age) && radialRecede >= v && mDir.Z >= -0.1)
                break; // the outcome is decided: the fuze can never fire again
            if (PropellantExhausted(t, age) && v < SpeedFloor) break; // out of energy
        }
        return false;
    }

    /// <summary>
    /// The distance from a point to a line segment (the same test the live proximity fuze
    /// uses — <c>WeaponsSystem.StepMissiles</c>): the missile's segment this step against
    /// the target's swept path. A zero-length segment (a stationary body) degrades to the
    /// point distance.
    /// </summary>
    private static double PointToSegment(Vec3 p, Vec3 a, Vec3 b)
    {
        var ab = b - a;
        var s = MathUtil.Clamp(Vec3.Dot(p - a, ab) / Math.Max(1e-9, Vec3.Dot(ab, ab)), 0, 1);
        return (p - (a + ab * s)).Length;
    }

    /// <summary>
    /// A deterministic side beam (horizontal, 90° from the line of sight): the break
    /// destination for a target with no tangential component (a pure radial flyer, e.g. a
    /// tail-chase) — the "left" beam, so the gate is reproducible.
    /// </summary>
    private static Vec3 BeamSide(Vec3 los)
    {
        var h = new Vec3(los.X, los.Y, 0);
        if (h.Length < 1e-6) return new Vec3(1, 0, 0); // a vertical line of sight: any horizontal beam
        return Vec3.FromHeading(Vec3.HeadingOf(los) + Math.PI / 2);
    }

    /// <summary>
    /// A direction with a commanded climb: the horizontal heading of <paramref name="dir"/>
    /// with a flight-path angle of <paramref name="climb"/> (the signed angle whose sine is
    /// the commanded vertical velocity at the current speed) — the wings-level resolution
    /// the live flight model applies to a climb command.
    /// </summary>
    private static Vec3 WithClimb(Vec3 dir, double climb)
    {
        var up = new Vec3(0, 0, 1);
        var h = dir - up * dir.Z;
        if (h.Length < 1e-6) return climb >= 0 ? up : new Vec3(0, 0, -1); // already vertical
        return h.Normalized * Math.Cos(climb) + up * Math.Sin(climb);
    }

    /// <summary>A direction with its descent removed (horizontal), for a target on the ground.</summary>
    private static Vec3 LevelOut(Vec3 dir)
    {
        var up = new Vec3(0, 0, 1);
        var h = dir - up * dir.Z;
        return h.Length > 1e-6 ? h.Normalized : Vec3.Zero;
    }

    /// <summary>The angle between two unit directions (rad).</summary>
    private static double AngleBetween(Vec3 a, Vec3 b) =>
        Math.Acos(MathUtil.Clamp(Vec3.Dot(a, b), -1, 1));

    /// <summary>
    /// Spherical interpolation (the same arc formula the live <c>Steer</c> uses): the
    /// exact direction for a constant turn rate — no chord error, so the coarse gate step
    /// integrates the turn exactly for a steady turn.
    /// </summary>
    private static Vec3 Slerp(Vec3 from, Vec3 to, double t, double angle)
    {
        var sinA = Math.Sin(angle);
        if (sinA < 1e-9) return to;
        return from * (Math.Sin((1.0 - t) * angle) / sinA) + to * (Math.Sin(t * angle) / sinA);
    }

    // --- Memoization (T4.1b) ---------------------------------------------------------

    /// <summary>
    /// The integration step (s) for the two-body intercept check: finer than the straight
    /// <see cref="RangeDt"/> (the turn dynamics need it) but still coarser than the sim's
    /// 0.1 s tick — the estimate is a coarse launch gate, and the result is memoized per
    /// geometry class, so the cost is bounded.
    /// </summary>
    private const double InterceptDt = 0.25;

    /// <summary>
    /// The coarser step (s) the intercept check uses in the coast phase (after burnout)
    /// once the missile is far from the target. The swept proximity fuze needs the live
    /// step while the missile is fast or close (a coarse step could tunnel past the fuse
    /// boundary), but a coasting missile more than <see cref="CoastAccuracyRange"/> away
    /// cannot reach the fuse in one step (at most <c>v·dt</c> + the target's own motion,
    /// well under the range), so the wider step only coarsens a phase where the fuze
    /// cannot fire. The 4-point fuze test is conservative (it can miss a kill, never
    /// claim one), so the coarser step keeps the gate sound: it can only shrink the
    /// no-escape range, never grow it.
    /// </summary>
    private const double CoastDt = 0.5;

    /// <summary>
    /// The range (m) within which the intercept check keeps the live step size in the
    /// coast phase (see <see cref="CoastDt"/>): closer than this, the missile can reach
    /// the proximity fuse within a step, so the swept fuze needs the finer step.
    /// </summary>
    private const double CoastAccuracyRange = 1_000.0;

    /// <summary>
    /// The memo's capacity: when exceeded the whole cache is cleared (a cold cache only
    /// costs recomputation — the value is a pure function of the key, so the sim's
    /// determinism is unaffected). A few thousand entries cover a battle's geometry classes.
    /// </summary>
    private const int NoEscapeMemoCap = 8_192;

    /// <summary>
    /// The process-wide no-escape memo. A concurrent dictionary, not a locked one: the sim
    /// is single-threaded per battle, but the test suite runs many battles in parallel, and
    /// a shared lock would make every gate call contend across test classes. With the
    /// canonical inputs a racy duplicate computation is harmless — it produces the same
    /// value — so the dictionary needs no lock at all.
    /// </summary>
    private static readonly ConcurrentDictionary<NoEscapeKey, double> _noEscapeMemo = new();

    /// <summary>
    /// The quantized key of the no-escape estimate: the gate runs for every missile ×
    /// contact every tick, so the two-body integration is memoized per (missile type,
    /// geometry class). The bands are coarse on purpose (1 km altitude, 11° target aspect,
    /// 17° launch aspect, 100 m/s speeds, 0.25 s reflex) — the estimate is a launch gate,
    /// not a fire-control solution. The integration runs on the canonical inputs of the
    /// class (<see cref="CanonicalInputs"/>), so the cached value is a pure function of the
    /// key: a hit returns exactly what any caller — in this battle or another, on any
    /// thread — would compute. The type hash covers the integration-relevant fields (not
    /// just the name), so a mutated catalog (the T4.1f mutation check) never reads a stale
    /// entry from an unmutated one.
    /// </summary>
    private struct NoEscapeKey : IEquatable<NoEscapeKey>
    {
        public long TypeHash;
        public int LaunchAlt;
        public int Aspect;
        public int LaunchAspect;
        public int LaunchSpeed;
        public int TargetSpeed;
        public bool IsStationary;
        public int Density;
        public int Reaction;

        public bool Equals(NoEscapeKey other) =>
            TypeHash == other.TypeHash && LaunchAlt == other.LaunchAlt &&
            Aspect == other.Aspect && LaunchAspect == other.LaunchAspect &&
            LaunchSpeed == other.LaunchSpeed && TargetSpeed == other.TargetSpeed &&
            IsStationary == other.IsStationary &&
            Density == other.Density && Reaction == other.Reaction;

        public override bool Equals(object? obj) => obj is NoEscapeKey k && Equals(k);

        public override int GetHashCode()
        {
            unchecked
            {
                var h = (int)TypeHash;
                h = (h * 397) ^ LaunchAlt;
                h = (h * 397) ^ Aspect;
                h = (h * 397) ^ LaunchAspect;
                h = (h * 397) ^ LaunchSpeed;
                h = (h * 397) ^ TargetSpeed;
                h = (h * 397) ^ (IsStationary ? 1 : 0);
                h = (h * 397) ^ Density;
                h = (h * 397) ^ Reaction;
                return h;
            }
        }
    }

    // --- Canonical geometry (T4.1b) ---------------------------------------------------
    // The memo's key quantizes the gate's inputs into geometry classes, and the integration
    // runs on the canonical representative of each class, so the cached value is a pure
    // function of the key. The bands below are the single source of truth for both the key
    // and the canonical inputs.

    /// <summary>The launch-altitude band (m): 1 km.</summary>
    private const double AltBand = 1_000.0;

    /// <summary>The target-aspect band (rad): ~11°.</summary>
    private const double AspectBand = 0.2;

    /// <summary>The launch-aspect band (rad): ~17°.</summary>
    private const double LaunchAspectBand = 0.3;

    /// <summary>The speed band (m/s): 100 m/s.</summary>
    private const double SpeedBand = 100.0;

    /// <summary>The air-density band (kg/m³): 1 g/m³.</summary>
    private const double DensityBand = 0.001;

    /// <summary>The reflex-length band (s): 0.25 s.</summary>
    private const double ReactionBand = 0.25;

    /// <summary>
    /// The reference range (m) of the canonical target: the search re-places the target
    /// along the line of sight, so any value works — it only fixes the class's frame.
    /// </summary>
    private const double CanonicalRange = 1_000.0;

    /// <summary>
    /// The angle between the launch velocity and the line of sight (rad, 0 = nose on the
    /// target) — the missile's initial turn loss. A stalled launch (speed &lt; 1 m/s) has
    /// no defined nose direction: it takes the nose-on value.
    /// </summary>
    private static double LaunchAspectOf(Vec3 launchVel, Vec3 los)
    {
        var speed = launchVel.Length;
        if (speed < 1.0) return 0.0;
        return AngleBetween(launchVel / speed, los);
    }

    /// <summary>
    /// The canonical inputs of a geometry class — a pure function of the key's bands: the
    /// representative engagement the integration runs for the whole class. The launcher
    /// sits at the class's altitude (the band midpoint) on a flat line of sight (east); it
    /// flies the class's launch speed at the class's launch aspect; the target flies level
    /// at the class's speed and aspect angle (a genuinely stationary target — speed &lt; 1
    /// m/s — is special-cased by <see cref="Intercept"/>), and the reflex and the air
    /// density are
    /// the class's band midpoints. The live-vs-gate measurement's cases (a level tail
    /// chase, a level crossing) are exactly this geometry; the altitude differential and a
    /// target's vertical component are coarseness the gate deliberately absorbs.
    /// </summary>
    private static (Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
        CanonicalInputs(NoEscapeKey k)
    {
        var launchPos = new Vec3(0, 0, (k.LaunchAlt + 0.5) * AltBand);
        var los = new Vec3(1, 0, 0); // flat, east
        var launchVel = Vec3.FromHeading(Math.PI / 2 + (k.LaunchAspect + 0.5) * LaunchAspectBand)
            * ((k.LaunchSpeed + 0.5) * SpeedBand);
        // A genuinely stationary target (speed < 1 m/s) is the Intercept's tSpeed0 < 1
        // special case (no break, no step). A moving target slower than one band is still
        // moving: band 0 canonicalises to the band midpoint (50 m/s), not to stationary —
        // otherwise a 99 m/s target would be modelled as a sitting duck and the gate would
        // be optimistic.
        var targetSpeed = k.IsStationary ? 0.0 : (k.TargetSpeed + 0.5) * SpeedBand;
        var aspect = (k.Aspect + 0.5) * AspectBand;
        // The target flies level, in the horizontal plane, at the class's aspect angle
        // (the sign of the tangential side is a mirror — the integration is symmetric).
        var targetVel = new Vec3(Math.Cos(aspect), Math.Sin(aspect), 0.0) * targetSpeed;
        var targetPos = launchPos + los * CanonicalRange;
        var reactionTime = (k.Reaction + 0.5) * ReactionBand;
        return (launchPos, launchVel, targetPos, targetVel, reactionTime, CanonicalWeather(k.Density));
    }

    /// <summary>
    /// The canonical weather of a density class: the temperature whose sea-level density
    /// is the band midpoint (the integration reads only <see cref="Weather.SeaLevelDensity"/>).
    /// </summary>
    private static Weather CanonicalWeather(int densityBand)
    {
        var rho = (densityBand + 0.5) * DensityBand;
        var kelvin = FlightModel.SeaLevelDensity / Math.Max(1e-9, Math.Abs(rho)) * 273.15;
        return new Weather { Temperature = kelvin - 273.15 }; // the getter clamps to [-60, 60] °C
    }

    /// <summary>
    /// A deterministic hash of the fields the no-escape integration reads (exact double
    /// bits — the fields are static per type, so there is no per-call variation to
    /// quantize): the energy-model fields, the turn limit, the proximity-fuze radius, and
    /// the seeker type (T4.3(d): the defender profile branches on it — a radar-guided
    /// missile is notched, an IR one is not). Two types that differ only in non-integration
    /// fields (the seeker error, the Pk) share a cache entry — the no-escape range does not
    /// depend on them — while a mutated catalog (the T4.1f mutation check) hashes
    /// differently and never reads a stale entry. LaunchRange and LethalRadius are folded
    /// in too (harmless over-keying: the caller applies LaunchRange as a cap, and the fuze
    /// uses Proximity, not LethalRadius, but keeping them makes a future field use safe).
    /// The hash is cached per type instance: the gate runs for every missile × contact
    /// every tick.
    /// </summary>
    private static readonly ConcurrentDictionary<MissileType, long> _typeHashCache = new();

    private static long TypeHash(MissileType t) => _typeHashCache.GetOrAdd(t, ComputeTypeHash);

    private static long ComputeTypeHash(MissileType t)
    {
        var h = 1469598103934665603L; // FNV-1a
        void Mix(double v)
        {
            var bits = BitConverter.DoubleToInt64Bits(v);
            for (var i = 0; i < 8; i++)
            {
                h ^= (bits >> (i * 8)) & 0xFFL;
                h *= 1099511628211L;
            }
        }
        Mix(t.IsRadarGuided ? 1.0 : 0.0); // T4.3(d): the defender profile reads the seeker type
        Mix(t.Speed);
        Mix(t.MaxTurnG);
        Mix(t.Proximity);
        Mix(t.LaunchMass);
        Mix(t.PropellantMass);
        Mix(t.BoostThrust);
        Mix(t.BoostTime);
        Mix(t.SustainThrust);
        Mix(t.SustainTime);
        Mix(t.ReferenceArea);
        Mix(t.Cd0);
        Mix(t.ClMax);
        Mix(t.LethalRadius);
        Mix(t.LaunchRange);
        return h;
    }
}

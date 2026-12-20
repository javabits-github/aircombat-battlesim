using System.Collections.Concurrent;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile launch gate (J2), extracted from <see cref="MissileKinematics"/>: the
/// integrated maximum range (T2.1b) and the memoized no-escape range (T4.1b). The gate is
/// a coarse launch filter, not a fire-control solution: it runs for every missile x
/// contact every tick, so the two-body check is memoized per geometry class and the
/// integration runs on each class's canonical inputs - the cached value is a pure function
/// of the key, and the sim's determinism never depends on which caller computed a class
/// first.
/// </summary>
internal static class MissileEnvelope
{
    // --- Launch envelope (T2.1b) ----------------------------------------------------

    /// <summary>
    /// The maximum time of flight (s) for the range integration: a safety cap so the
    /// integration always terminates. A real AAM does not fly for more than a couple of
    /// minutes; the physical exhaustion condition (propellant gone and speed below the
    /// floor) normally ends the flight well before this.
    /// </summary>
    internal const double MaxTimeOfFlight = 300.0;

    /// <summary>
    /// The integration step (s) for the range estimate. Coarser than the sim's 0.1 s tick:
    /// the range estimate is a coarse launch gate (called for every missile x contact every
    /// tick by the pilot), so it trades a little accuracy for speed. The energy model is the
    /// same as the live flight (<see cref="MissileAero.StepSpeed"/>); only the step size differs.
    /// </summary>
    private const double RangeDt = 0.5;

    /// <summary>
    /// The representative evade reflex (s): the delay between a missile-approach warning and
    /// the target's defensive break. The T1.4 reaction gate holds the Evade decision for 25%
    /// of the skill-scaled reaction time (0.25-0.75 s); the envelope uses the median of that
    /// range (a typical, mid-skill pilot) as a coarse, honest model parameter - the launcher
    /// does not know the target's skill. The launch envelope models the reflex honestly: the
    /// target flies straight on its current velocity during it, then runs the live evade
    /// profile - a beam break or a cold turn away from the missile (the two-body
    /// <see cref="MissileIntercept.Intercept"/>); the legacy (non-energy) path uses the older radial-flee
    /// approximation. A shot whose fly-out is shorter than the reflex is effectively
    /// unavoidable (the missile arrives before the target can break); a longer one lets the
    /// target break away.
    /// </summary>
    public const double EvadeReactionTime = 0.5;

    /// <summary>
    /// Integrate the missile's energy model over a straight flight following a constant
    /// flight-path angle, and return the total path distance covered (<c>range</c>) and the
    /// maximum net gap closed on a radially-fleeing target (<c>maxClosure</c>). This is the
    /// physical range estimate that underpins the launch envelope (T2.1b): it is integrated
    /// from the same energy model that steps the live missile (<see cref="MissileAero.StepSpeed"/>), so
    /// the envelope and the flight agree. The flight starts at <paramref name="launchAltitude"/>
    /// with <paramref name="launchSpeed"/> (the missile inherits the launcher's velocity; the
    /// speed is capped at the peak, <c>max(Type.Speed, launchSpeed)</c> - the same cap the
    /// live flight uses) and follows <paramref name="pathAngle"/> (0 = level, positive =
    /// climbing); the gravity term accounts for the energy cost of climbing.
    ///
    /// <para>The altitude is integrated along the path (T4.1a): the drag is evaluated at the
    /// current altitude, so a climbing shot flies into thinner air (less drag, more range)
    /// while a diving one flies into denser air. This mirrors the live flight, which also
    /// evaluates drag at the missile's current altitude - the gate and the fly-out see the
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
            var mass = MissileAero.MassAt(t, age);
            var thrust = MissileAero.ThrustAt(t, age);
            var drag = MissileAero.Drag(t, v, z, age, weather, loadFactor: 1.0); // straight flight (1 g), current altitude
            var dvDt = (thrust - drag) / mass - FlightModel.G * sinGamma;
            v = MathUtil.Clamp(v + dvDt * dt, 0.0, cap);
            z = Math.Max(0.0, z + v * sinGamma * dt); // T4.1a: integrate the altitude (density follows)
            dist += v * dt;
            age += dt;
            // The net gap closed on the target: the missile's path distance minus the
            // distance the target has gained (T1.4 evade reflex). This is the *legacy*
            // (non-energy) radial approximation: the target flies straight on its current
            // heading during the reflex, then flees radially at its full speed. The
            // energy-model gate (<see cref="MissileIntercept.Intercept"/>) supersedes it with the live
            // beam-break/cold-turn profile. A shot whose fly-out is shorter than
            // the reflex closes the full gap (unavoidable); a longer one lets the target break
            // away. A target already fleeing radially (targetRadialSpeed == targetSpeed, a
            // tail-chase) keeps running, so the reflex is a no-op and this reduces to the
            // straight-fleeing model.
            var targetGained = targetRadialSpeed * Math.Min(age, reactionTime)
                             + targetSpeed * Math.Max(0.0, age - reactionTime);
            var closure = dist - targetGained;
            if (closure > maxClosure) maxClosure = closure;
            if (MissileAero.PropellantExhausted(t, age) && v < MissileAero.SpeedFloor) break;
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
        // solves for. Kept small - the range estimate is a coarse gate called often.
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
        if (!MissileAero.HasEnergyModel(t)) return t.MaxRange;
        // The target params (radial speed, airspeed, reaction time) only affect the no-escape
        // closure, not the missile's own range, so MaxRange passes zeros (a non-fleeing target).
        return IterateFlight(t, launchAltitude, launchSpeed, targetAltitude, 0.0, 0.0, 0.0, weather).range;
    }

    /// <summary>
    /// The no-escape range (m): the maximum range from which a missile of type
    /// <paramref name="t"/> can still intercept the target. The target's escape is modeled
    /// as a full two-body problem (T4.1b): it flies straight on its current velocity
    /// (<paramref name="targetVel"/>) during the evade reflex (the T1.4
    /// <paramref name="reactionTime"/>), then runs the live <c>DoEvade</c> profile - a
    /// break to the beam with a shallow dive (the <c>BreakAway</c> law), or, if it cannot
    /// out-turn the missile (the DoEvade F-pole check), it turns cold - directly away from
    /// the missile (the live <c>DoEvade</c> fallback, <c>away = HeadingOf(a.Pos - threatPos)</c>)
    /// - with a full-rate dive (the <c>YoYo</c> law) and the afterburner - so its radial
    /// escape is not the whole story. The missile flies the *same* model it will fly live:
    /// the <c>Steer</c> guidance law (a lead point on the target's predicted position, the
    /// turn capped by the aero-g limit, the load factor feeding the induced drag) stepped
    /// by <see cref="MissileAero.StepSpeed"/>, from the live missile's initial state
    /// (<paramref name="launchPos"/> + <paramref name="launchVel"/> - the gate and the
    /// fly-out agree). Beyond the no-escape range the missile runs out of energy before it
    /// closes within the proximity-fuze radius, so the launch is a waste.
    ///
    /// <para>The estimate is memoized per (missile type, geometry class): the gate runs
    /// for every missile x contact every tick, and the two-body integration is a coarse
    /// launch gate, not a fire-control solution. The integration runs on the *canonical*
    /// inputs of the geometry class (<see cref="CanonicalInputs"/>), so the cached value is
    /// a pure function of the key (<see cref="NoEscapeKey"/>): every caller - in this
    /// battle or any other, on any thread - gets exactly the value that class defines, and
    /// the sim's determinism never depends on which caller computed a class first. The
    /// canonical geometry is a level engagement (a flat line of sight, a level defender at
    /// the class's aspect angle) - the live-vs-gate measurement's cases; the altitude
    /// differential and a target's vertical component are coarseness the gate deliberately
    /// absorbs.</para>
    ///
    /// <para>For a missile without the energy model, returns the legacy estimate
    /// (<c>MaxRange * (1 - radial/Speed)</c>) - the reflex and the break are features of
    /// the energy model.</para>
    /// </summary>
    public static double NoEscapeRange(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
    {
        var toTarget = targetPos - launchPos;
        var dist = Math.Max(1.0, toTarget.Length);
        var los = toTarget / dist;
        var radial = Math.Max(0.0, Vec3.Dot(targetVel, los));
        if (!MissileAero.HasEnergyModel(t))
            return t.MaxRange * (1.0 - radial / Math.Max(1.0, t.Speed));

        var key = new NoEscapeKey
        {
            TypeHash = TypeHash(t),
            LaunchAlt = (int)(launchPos.Z / Tuning.Gate.AltBand),
            Aspect = (int)(RadialAspect(targetVel, los) / Tuning.Gate.AspectBand),
            LaunchAspect = (int)(LaunchAspectOf(launchVel, los) / Tuning.Gate.LaunchAspectBand),
            LaunchSpeed = (int)(launchVel.Length / Tuning.Gate.SpeedBand),
            TargetSpeed = (int)(targetVel.Length / Tuning.Gate.SpeedBand),
            IsStationary = targetVel.Length < 1.0,
            Density = (int)(weather.SeaLevelDensity / Tuning.Gate.DensityBand),
            Reaction = (int)(reactionTime / Tuning.Gate.ReactionBand), // the reflex length is an input, so it keys the cache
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
    /// sight (0 = fleeing radially, π/2 = crossing, π = head-on). The full angle - not
    /// just the radial component - is what the defender model needs (T4.1b).
    /// </summary>
    private static double RadialAspect(Vec3 targetVel, Vec3 los)
    {
        var speed = targetVel.Length;
        if (speed < 1.0) return 0.0; // a stationary target has no aspect
        return WeaponsGeometry.AngleBetween(targetVel / speed, los);
    }

    /// <summary>
    /// The no-escape range (m) from a coarse search: the maximum range on the launch line
    /// of sight from which <see cref="MissileIntercept.Intercept"/> succeeds. The geometry (the aspect and
    /// the altitudes) is held on the line of sight, so the search is one-dimensional. The
    /// scan is coarse on purpose - the estimate is a launch gate - and the result is
    /// memoized by the caller per geometry class (the search runs on the class's canonical
    /// inputs, <see cref="CanonicalInputs"/>, so it is a pure function of the key).
    /// </summary>
    private static double SearchNoEscape(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
    {
        var toTarget = targetPos - launchPos;
        var dist0 = Math.Max(1.0, toTarget.Length);
        var los = toTarget / dist0;
        // The search domain is the missile's physical range (the integrated max range - a
        // turning flight covers no more ground than the straight one, so it is a safe
        // upper bound). The design LaunchRange is a separate gate constraint the caller
        // applies, so NoEscapeRange keeps its pre-T4.1b semantics (the caller's
        // min(LaunchRange, noEscape) is unchanged).
        var cap = Math.Max(1.0, MaxRange(t, launchPos.Z, Math.Max(1.0, launchVel.Length), targetPos.Z, weather));

        // The scan includes r = 0 (a degenerate intercept: the target is on our head) so
        // the search always has a lower bound. This matters for a target that can out-turn
        // the missile (the F-pole "break is effective" case): the intercept only succeeds
        // at close range (the missile wins the race before the break completes), and the
        // no-escape range is that close-range boundary - not a far one.
        //
        // The intercept verdict is not monotone in range: the defender's break/notch phase
        // timing and the coarse lead predictor produce alternating hit/miss bands, so the
        // coarse uniform scan can step over every band and collapse the envelope to a
        // sub-kilometre value (the "few BVR shots" defect: at 11 km / 500 m/s the AIM-120D
        // no-escape collapsed from ~22 km to ~0.75 km because the 8-point grid missed the
        // 15-21 km band). Keep the coarse scan's result when it finds a hit; when it finds
        // none beyond r = 0, rescan the BVR window at a fixed 1 km step so a hit band cannot
        // be stepped over.
        const int n = Tuning.Gate.ScanPoints; // the scan resolution (the registry's value)
        var best = 0.0;
        var bestIdx = -1;
        for (var i = 0; i <= n; i++)
        {
            var r = cap * i / n;
            if (MissileIntercept.Intercept(t, launchPos, launchVel, launchPos + los * r, targetVel, reactionTime, weather))
            {
                best = r;
                bestIdx = i;
            }
        }
        var lo = 0.0;
        var hi = 0.0;
        if (bestIdx is > 0 and < n)
        {
            lo = cap * bestIdx / n;
            hi = cap * (bestIdx + 1) / n;
        }
        else if (bestIdx == n)
        {
            return cap; // the full physical range is inside the envelope
        }
        else if (bestIdx < 0)
        {
            return 0.0; // not even the degenerate r = 0 shot hits
        }
        else
        {
            // The coarse grid found no hit beyond r = 0: rescan the first half of the
            // range at a fixed 1 km step so a narrow hit band cannot be stepped over.
            const double fineStep = 1_000.0;
            var fineCap = 0.5 * cap;
            var m = (int)(fineCap / fineStep);
            for (var i = 1; i <= m; i++)
            {
                var r = i * fineStep;
                if (MissileIntercept.Intercept(t, launchPos, launchVel, launchPos + los * r, targetVel, reactionTime, weather))
                {
                    best = r;
                    bestIdx = -1;
                }
            }
            if (best > 0)
            {
                lo = best;
                hi = Math.Min(cap, best + fineStep);
            }
            else
            {
                // No hit beyond r = 0: refine the close-range boundary between r = 0 and
                // the first coarse sample.
                lo = 0.0;
                hi = cap / n;
            }
        }
        // A few bisection steps between the last hit and the first miss (robust to the
        // non-monotonic wiggles: it refines the found boundary, not a root).
        if (hi > lo)
        {
            for (var i = 0; i < 3; i++)
            {
                var mid = 0.5 * (lo + hi);
                if (MissileIntercept.Intercept(t, launchPos, launchVel, launchPos + los * mid, targetVel, reactionTime, weather))
                    lo = mid;
                else
                    hi = mid;
            }
            best = 0.5 * (lo + hi);
        }
        return best;
    }

    // --- Memoization (T4.1b) ---------------------------------------------------------
    // The integration steps (InterceptDt / CoastDt) and the geometry bands moved to the
    // central tuning registry (B3): Tuning.Gate. The memoization machinery stays here.

    // The integration steps (InterceptDt / CoastDt) and the geometry bands moved to the
    // central tuning registry (B3): Tuning.Gate. The memoization machinery stays here.

    /// <summary>
    /// The memo's capacity: when exceeded the whole cache is cleared (a cold cache only
    /// costs recomputation - the value is a pure function of the key, so the sim's
    /// determinism is unaffected). A few thousand entries cover a battle's geometry classes.
    /// </summary>
    private const int NoEscapeMemoCap = 32_768;

    /// <summary>
    /// The process-wide no-escape memo. A concurrent dictionary, not a locked one: the sim
    /// is single-threaded per battle, but the test suite runs many battles in parallel, and
    /// a shared lock would make every gate call contend across test classes. With the
    /// canonical inputs a racy duplicate computation is harmless - it produces the same
    /// value - so the dictionary needs no lock at all.
    /// </summary>
    private static readonly ConcurrentDictionary<NoEscapeKey, double> _noEscapeMemo = new();

    /// <summary>
    /// The quantized key of the no-escape estimate: the gate runs for every missile x
    /// contact every tick, so the two-body integration is memoized per (missile type,
    /// geometry class). The bands are coarse on purpose (1 km altitude, 11° target aspect,
    /// 17° launch aspect, 100 m/s speeds, 0.25 s reflex) - the estimate is a launch gate,
    /// not a fire-control solution. The integration runs on the canonical inputs of the
    /// class (<see cref="CanonicalInputs"/>), so the cached value is a pure function of the
    /// key: a hit returns exactly what any caller - in this battle or another, on any
    /// thread - would compute. The type hash covers the integration-relevant fields (not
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
    // function of the key. The quantization bands are the single source of truth for both
    // the key and the canonical inputs - they live in the central tuning registry (B3):
    // Tuning.Gate (AltBand / AspectBand / LaunchAspectBand / SpeedBand / DensityBand /
    // ReactionBand / CanonicalRange).

    /// <summary>
    /// The angle between the launch velocity and the line of sight (rad, 0 = nose on the
    /// target) - the missile's initial turn loss. A stalled launch (speed &lt; 1 m/s) has
    /// no defined nose direction: it takes the nose-on value.
    /// </summary>
    private static double LaunchAspectOf(Vec3 launchVel, Vec3 los)
    {
        var speed = launchVel.Length;
        if (speed < 1.0) return 0.0;
        return WeaponsGeometry.AngleBetween(launchVel / speed, los);
    }

    /// <summary>
    /// The canonical inputs of a geometry class - a pure function of the key's bands: the
    /// representative engagement the integration runs for the whole class. The launcher
    /// sits at the class's altitude (the band midpoint) on a flat line of sight (east); it
    /// flies the class's launch speed at the class's launch aspect; the target flies level
    /// at the class's speed and aspect angle (a genuinely stationary target - speed &lt; 1
    /// m/s - is special-cased by <see cref="MissileIntercept.Intercept"/>), and the reflex and the air
    /// density are
    /// the class's band midpoints. The live-vs-gate measurement's cases (a level tail
    /// chase, a level crossing) are exactly this geometry; the altitude differential and a
    /// target's vertical component are coarseness the gate deliberately absorbs.
    /// </summary>
    private static (Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
        CanonicalInputs(NoEscapeKey k)
    {
        var launchPos = new Vec3(0, 0, (k.LaunchAlt + 0.5) * Tuning.Gate.AltBand);
        var los = new Vec3(1, 0, 0); // flat, east
        var launchVel = Vec3.FromHeading(Math.PI / 2 + (k.LaunchAspect + 0.5) * Tuning.Gate.LaunchAspectBand)
            * ((k.LaunchSpeed + 0.5) * Tuning.Gate.SpeedBand);
        // A genuinely stationary target (speed < 1 m/s) is the Intercept's tSpeed0 < 1
        // special case (no break, no step). A moving target slower than one band is still
        // moving: band 0 canonicalises to the band midpoint (50 m/s), not to stationary -
        // otherwise a 99 m/s target would be modelled as a sitting duck and the gate would
        // be optimistic.
        var targetSpeed = k.IsStationary ? 0.0 : (k.TargetSpeed + 0.5) * Tuning.Gate.SpeedBand;
        var aspect = (k.Aspect + 0.5) * Tuning.Gate.AspectBand;
        // The target flies level, in the horizontal plane, at the class's aspect angle
        // (the sign of the tangential side is a mirror - the integration is symmetric).
        var targetVel = new Vec3(Math.Cos(aspect), Math.Sin(aspect), 0.0) * targetSpeed;
        var targetPos = launchPos + los * Tuning.Gate.CanonicalRange;
        var reactionTime = (k.Reaction + 0.5) * Tuning.Gate.ReactionBand;
        return (launchPos, launchVel, targetPos, targetVel, reactionTime, CanonicalWeather(k.Density));
    }

    /// <summary>
    /// The canonical weather of a density class: the temperature whose sea-level density
    /// is the band midpoint (the integration reads only <see cref="Weather.SeaLevelDensity"/>).
    /// </summary>
    private static Weather CanonicalWeather(int densityBand)
    {
        var rho = (densityBand + 0.5) * Tuning.Gate.DensityBand;
        var kelvin = FlightModel.SeaLevelDensity / Math.Max(1e-9, Math.Abs(rho)) * 273.15;
        return new Weather { Temperature = kelvin - 273.15 }; // the getter clamps to [-60, 60] °C
    }

    /// <summary>
    /// A deterministic hash of the fields the no-escape integration reads (exact double
    /// bits - the fields are static per type, so there is no per-call variation to
    /// quantize): the energy-model fields, the turn limit, the seeker gimbal limit (F1:
    /// the gate's fly-out steers only inside the cone), the proximity-fuze radius, and
    /// the seeker type (T4.3(d): the defender profile branches on it - a radar-guided
    /// missile is notched, an IR one is not). Two types that differ only in non-integration
    /// fields (the seeker error, the Pk) share a cache entry - the no-escape range does not
    /// depend on them - while a mutated catalog (the T4.1f mutation check) hashes
    /// differently and never reads a stale entry. LaunchRange and LethalRadius are folded
    /// in too (harmless over-keying: the caller applies LaunchRange as a cap, and the fuze
    /// uses Proximity, not LethalRadius, but keeping them makes a future field use safe).
    /// The hash is cached per type instance: the gate runs for every missile x contact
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
        Mix(t.GimbalLimit); // F1: the gate's fly-out reads the seeker cone - a gimbal-only
                            // mutation must hash differently (the T4.1f stale-entry rule)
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
        // Decision 10 (c): the gate's fly-out now reads the loft profile - a shot beyond a
        // quarter of the design max range climbs at LoftAngle through the whole burn. Both
        // the loft angle and the range that sets its threshold are integration-relevant, so
        // a loft-only mutation must hash differently (the T4.1f stale-entry rule).
        Mix(t.LoftAngle);
        Mix(t.MaxRange);
        return h;
    }
}

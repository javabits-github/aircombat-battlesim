using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The gate's two-body intercept model (J2), extracted from <see cref="MissileKinematics"/>:
/// the representative defender - the live <see cref="DefenderProfile"/> card, instantiated
/// with the gate's representative airframe and reflex - against the coarse lead-point
/// predictor, the shared energy model, and the swept proximity fuze. The live fly-out is
/// <see cref="MissileGuidance"/>, not this: the gate is a launch filter.
/// </summary>
internal static class MissileIntercept
{
    // --- Defender model (T4.1b) -----------------------------------------------------

    /// <summary>
    /// The representative sustained G limit of the target airframe (g): the launcher does
    /// not know the target's airframe (honest sensing), so the gate assumes a typical
    /// fighter (a sustained 7 g; the F-16's maxG is 9.0, older airframes less) - a lumped
    /// model parameter, like <see cref="MissileEnvelope.EvadeReactionTime"/>.
    /// </summary>
    public const double DefenderMaxG = 7.0;

    /// <summary>
    /// The representative defender's turn rate (rad/s) at a given speed: the shared
    /// hard-bank skeleton (<see cref="DefenderProfile.HardBankTurnRate"/>) with the gate's
    /// representative sustained G limit - the same formula the live
    /// <c>Aircraft.InstantaneousTurnRate</c> uses (minus its lift-capacity cap: the gate
    /// does not know the target's wing), so the gate's break-vs-dive decision mirrors the
    /// live defender's F-pole check.
    /// </summary>
    public static double DefenderTurnRate(double speed) =>
        DefenderProfile.HardBankTurnRate(speed, DefenderMaxG);

    // The defender evasion policy - the phase timing (the Break/Notch safety caps), the
    // climb rules (+/-80 m/s around 3 km, the 150 m/s extension), the combat-altitude floor,
    // the F-pole turn-capability rule - lives in AI.DefenderProfile (B1): the same card the
    // live BFM flies, consumed at the use sites below. What remains in this file is the
    // gate's integration fidelity: the representative airframe (DefenderMaxG above,
    // DefenderAccel/DefenderMaxSpeed below) and reflex (EvadeReactionTime above) that
    // instantiate that card in the two-body model.

    /// <summary>
    /// The representative afterburner acceleration (m/s^2): every live evade branch lights
    /// the afterburner, and the measured live profile gains ~300 -> 500 m/s in ~28 s
    /// (~7 m/s^2 net of drag). The gate applies a constant representative net acceleration
    /// (the gravity term of the dive is subsumed in the measured net).
    /// </summary>
    private const double DefenderAccel = 7.0;

    /// <summary>
    /// The representative fighter's afterburner max speed (m/s): the cap on the defender's
    /// afterburner acceleration - a typical modern fighter's flat-out speed (F-16 ~ 650,
    /// MiG-29 ~ 658, Su-27 ~ 700). A defender that enters faster than this is capped at
    /// its own speed (it cannot accelerate beyond its airframe's limit).
    /// </summary>
    private const double DefenderMaxSpeed = 650.0;

    /// <summary>
    /// The guidance acceleration-lead time (s) of the gate's two-body mirror: the target's
    /// turn acceleration is extrapolated for at most this long, so a turning target's
    /// acceleration cannot aim the missile kilometres off against a steady one. (The live
    /// fly-out no longer has an equivalent - T4.3(a) moved it to proportional navigation,
    /// which reads the LOS rate directly; the gate keeps the coarser lead-point predictor
    /// as a launch filter.)
    /// </summary>
    private const double AccLeadTime = 5.0;

    /// <summary>
    /// The range (m) within which the intercept check keeps the live step size in the
    /// coast phase (see <see cref="Tuning.Gate.CoastDt"/>): closer than this, the missile
    /// can reach the proximity fuse within a step, so the swept fuze needs the finer step.
    /// </summary>
    private const double CoastAccuracyRange = 1_000.0;

    /// <summary>
    /// One sample of the gate's defender model (B1 measurement scaffolding): the age (s),
    /// position, speed (m/s), and commanded vertical velocity (m/s) of the two-body
    /// defender at one integration step. <see cref="Intercept"/> records them only when a
    /// trace list is supplied - the gate-vs-live defender cross-check observes the policy
    /// the gate models against the live pilot's; the simulation never traces, so the
    /// gate's behaviour (and the golden) is unchanged.
    /// </summary>
    internal readonly record struct DefenderSample(double Age, Vec3 Pos, double Speed, double ClimbCmd);

    /// <summary>
    /// The two-body intercept check (T4.1b): does a missile of type <paramref name="t"/>,
    /// launched from <paramref name="launchPos"/> with <paramref name="launchVel"/>, get
    /// its proximity fuze to fire before it runs out of energy? The target runs the
    /// representative defensive sequence (the live <c>DoEvade</c> profile, measured against
    /// the live sim): straight on its current velocity during the evade reflex, then -
    /// depending on the F-pole check (can it out-turn the missile?) - either a beam phase
    /// (T4.3(d): a <b>notch</b> - the beam held level for the <c>Notch</c> safety cap -
    /// against a radar-guided missile, the live <c>Notch</c> law; the plain
    /// <c>BreakAway</c> beam break with a shallow dive against an IR one), or - if it
    /// cannot out-turn the missile - turns cold directly away from it (the live
    /// <c>DoEvade</c> fallback), a full-rate dive (the live <c>YoYo</c> law) and the
    /// afterburner, trading altitude for the speed to out-run it. Both are suppressed
    /// to level flight below the combat-altitude floor (the live
    /// <c>ApplyCombatAltitudeHold</c>) and capped at the representative max speed; the
    /// beam phase is time-limited (the <c>Break</c>/<c>Notch</c> safety caps), after
    /// which the pilot keeps breaking directly away from the missile (the <c>DoEvade</c>
    /// fallback). The missile flies the gate's coarser lead-point predictor (the
    /// T4.3(a) boundary - the live fly-out's proportional navigation is not mirrored
    /// here: the gate is a launch filter, not the fly-out) and is stepped by the same
    /// energy model (<see cref="MissileAero.StepSpeed"/>).
    ///
    /// <para>The kill test is the live <b>swept</b> proximity fuze: each step compares the
    /// missile's path segment against the target's swept path (the four endpoint-to-segment
    /// distances, as in <c>WeaponsSystem.StepMissiles</c>) and fires at the proximity fuse
    /// radius. The sweep is what makes the coarse step tunnel-safe - a missile at 850 m/s
    /// moves ~200 m per step, far more than the fuse radius, so an endpoint-only gap test
    /// would jump straight over it. A missile that hits the ground is destroyed, as in the
    /// live sim - but the gate has no map access, so the ground is the flat <c>z = 0</c>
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

        // Decision 10 (c): the loft - the gate models the profile the fly-out actually flies.
        // A shot beyond a quarter of the design max range lofts (the same predicate as the
        // launch decision, MissileEmployment): it climbs at LoftAngle through the whole burn,
        // coasts in thin air, then the steer resumes (the terminal dive). The gate and the
        // fly-out now agree on the profile - the two-body check no longer models a direct
        // flight the missile never flies. (Measured, bvr-launch-profile-analysis section 8:
        // the loft-aware envelope is neutral against evading geometries and shorter against
        // near-stationary ones - the gate's representative defender evades, where the loft's
        // reach gain exists only against a never-reacting target - so this is a consistency
        // fix that also retires the loft-and-miss false-positive, not an envelope extension.)
        var launchRange0 = Math.Max(1.0, toT0.Length);
        var lofting = t.LoftAngle > 0 && launchRange0 > 0.25 * t.MaxRange;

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
        // the turn rate rises with speed (the aero-g grows with v^2, faster than the 1/v
        // falloff), so the cruise state is the binding one. The launch mass (age 0) is
        // the heaviest - the conservative side of the aero-g.
        var missileTurn = Math.Min(t.MaxTurnG, MissileAero.AeroG(t, t.Speed, launchPos.Z, 0.0, weather)) * FlightModel.G / Math.Max(1.0, t.Speed);
        var defenderTurn = DefenderTurnRate(tSpeed);
        var canOutTurn = tSpeed0 > 1.0 && defenderTurn > missileTurn;
        // The break destination: the beam (the tangential component, perpendicular to the
        // line of sight) - a pure radial flyer (a tail-chase) gets the deterministic side
        // beam. The live break turns away from the missile; for a target whose velocity is
        // mostly tangential (a crossing) the two agree, and for a radial flyer against an
        // agile missile the F-pole branch (the extension) applies anyway.
        var tTan = targetVel - los * Vec3.Dot(targetVel, los);
        var beam = tTan.Length > 1.0 ? tTan.Normalized : BeamSide(los);
        // The live evade is a time-limited maneuver (the Break's safety cap), after which
        // the pilot keeps breaking away from the missile at full throttle (the DoEvade
        // fallback) - the escape phase. T4.3(d): a radar-guided missile is *notched*
        // first - the defender holds the beam (the live Notch law) for the notch's safety
        // cap before the same escape phase - so the gate's defender shows the same phase
        // (otherwise it would bless shots the fly-out defeats). The F-pole extension is
        // sustained instead (the live BFM re-selects it each tick while the F-pole holds),
        // so it has no phase.
        var breakEnd = reactionTime + DefenderProfile.BreakDuration;
        var notchEnd = reactionTime + DefenderProfile.NotchDuration;
        // The afterburner cap: the representative max speed, or the entry speed if the
        // defender is already faster than the representative airframe.
        var tSpeedCap = Math.Max(tSpeed0, DefenderMaxSpeed);

        var tVel = tDir * tSpeed;
        var lastDist = Math.Max(1.0, (targetPos - launchPos).Length);
        while (age < MissileEnvelope.MaxTimeOfFlight)
        {
            // The step size: the live dt while the missile is boosting, or is within
            // <see cref="CoastAccuracyRange"/> of the target (where the swept fuze needs
            // accuracy); the coarser coast step once it is burning off and far away (a
            // kill is impossible that far out - see Tuning.Gate.CoastDt).
            var dt = MissileAero.PropellantExhausted(t, age) && lastDist > CoastAccuracyRange ? Tuning.Gate.CoastDt : Tuning.Gate.InterceptDt;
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
                    // phase is level (the live Notch law - an aspect maneuver, not an
                    // energy trade); the break is a shallow dive above its threshold (a
                    // climb below it); the F-pole extension is a full-rate dive. All are
                    // suppressed to level flight below the combat-altitude floor (the live
                    // ApplyCombatAltitudeHold).
                    climbCmd = canOutTurn
                        ? (t.IsRadarGuided && age < notchEnd ? 0.0 // the notch phase: level
                           : tPos.Z > DefenderProfile.BreakClimbAltitude
                               ? -DefenderProfile.BreakClimb : DefenderProfile.BreakClimb)
                        : -DefenderProfile.MaxClimb;
                    if (tPos.Z < DefenderProfile.CombatAltitudeFloor) climbCmd = 0.0;
                    var climb = Math.Asin(MathUtil.Clamp(climbCmd / Math.Max(1.0, tSpeed), -1.0, 1.0));
                    // The heading: notch/break toward the beam (the DoEvade out-turn case),
                    // then turn cold; or, when the defender cannot out-turn the missile,
                    // turn cold directly - directly away from the missile. The unloaded
                    // extension is a *running* dive (the live DoEvade fallback turns away
                    // from the threat: `away = HeadingOf(a.Pos - threatPos)`), not a dive
                    // along the current heading. A head-on target that keeps its heading
                    // is not escaping at all - treating that as the extension is what let
                    // the gate bless 40-80 km shots that expired short (the defender was
                    // modeled flying *into* the missile, so its escape cost nothing).
                    // T4.3(d): a radar-guided missile gets the longer notch phase (the beam
                    // held until the notch cap), an IR missile the plain break phase.
                    var away = (tPos - mPos).Normalized;
                    var beamPhaseEnd = t.IsRadarGuided ? notchEnd : breakEnd;
                    var baseDir = canOutTurn
                        ? (age < beamPhaseEnd ? beam : away)
                        : away;
                    var dest = WithClimb(baseDir, climb);
                    var angle = WeaponsGeometry.AngleBetween(tDir, dest);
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
            // The target's acceleration (the finite difference of its velocity) - the
            // deterministic stand-in for the live (noisy) acceleration estimate: zero on
            // the reflex (straight, constant speed), centripetal plus the dive gain during
            // the break, zero again once the break is complete.
            var turnAcc = (tVel - tVelOld) / dt;

            // --- Missile step: the live Steer guidance law ---
            var toT = tPos - mPos;
            var dist = Math.Max(1.0, toT.Length);
            // F1: the seeker gimbal - the same cone test the live fly-out asks (the single
            // policy source): the seeker tracks only while the target stays within the
            // gimbal limit of the missile's axis. A radar-guided missile that loses the
            // seeker cone keeps the predictor steer - the coarse stand-in for the launcher's
            // midcourse picture the live model falls through to (the gate assumes the
            // picture is held, as it is at launch). An IR missile has no datalink to fall
            // back on: it flies straight while blind (the coarse stand-in for the live
            // coast), and the steer resumes when the target re-enters the cone.
            var seekerBlind = !WeaponsGeometry.SeekerInGimbal(mDir, toT, t.GimbalLimit) && !t.IsRadarGuided;
            // The time-to-go uses the closing speed (the live S2 fix), floored at half the
            // missile speed so a crossed-behind target still yields a finite tGo.
            var closing = v - Vec3.Dot(tVel, toT / dist);
            var tGo = dist / Math.Max(1.0, closing < v * 0.5 ? v : closing);
            var tAcc = Math.Min(tGo, AccLeadTime);
            var predicted = tPos + tVel * tGo + turnAcc * (tAcc * tAcc * 0.5);
            var wanted = (predicted - mPos).Normalized;
            var cosA = MathUtil.Clamp(Vec3.Dot(mDir, wanted), -1, 1);
            var angleM = Math.Acos(cosA);
            var maxG = Math.Min(t.MaxTurnG, MissileAero.AeroG(t, v, mPos.Z, age, weather));
            double loadFactor;
            if (seekerBlind)
            {
                // The seeker is blind and there is no midcourse to fall back on: the
                // missile holds its axis straight (the live coast's coarse stand-in).
                loadFactor = 1.0;
            }
            else if (angleM < 1e-6)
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

            // Decision 10 (c): the loft - during the burn the flight path is held at
            // LoftAngle (the horizontal heading is the steer's, the speed unchanged) -
            // exactly the live guidance block's overwrite (T2.1c, MissileGuidance). After
            // the burn the steer resumes and the missile dives onto the target; the climb
            // bleeds speed via the gravity term and the coast runs in thinner air (less
            // drag), so the gate sees the same range stretch the fly-out gets.
            if (lofting && age < t.TotalBurnTime)
            {
                var h = new Vec3(mDir.X, mDir.Y, 0);
                var hLen = h.Length;
                var hDir = hLen > 1e-6 ? h / hLen : Vec3.FromHeading(0);
                mDir = hDir * Math.Cos(t.LoftAngle) + new Vec3(0, 0, Math.Sin(t.LoftAngle));
            }

            // --- Missile step: the live StepSpeed energy model ---
            var mPosPrev = mPos; // for the swept fuze
            var mass = MissileAero.MassAt(t, age);
            var thrust = MissileAero.ThrustAt(t, age);
            var drag = MissileAero.Drag(t, v, mPos.Z, age, weather, loadFactor);
            var gamma = Math.Asin(MathUtil.Clamp(mDir.Z, -1, 1));
            v = MathUtil.Clamp(v + ((thrust - drag) / mass - FlightModel.G * Math.Sin(gamma)) * dt, 0.0, cap);
            mPos = mPos + mDir * (v * dt);
            lastDist = Math.Max(1.0, (tPos - mPos).Length); // for the next step's dt

            // Terrain: the live missile is destroyed on ground contact (a flat z = 0
            // ground - the gate has no map access). A missile that hits the ground
            // cannot fire its fuze, whatever the geometry.
            if (mPos.Z < 0.0) return false;

            // --- Kill test: the live swept proximity fuze (tunnel-safe) ---
            var fuseDist = Math.Min(
                Math.Min(WeaponsGeometry.PointToSegment(tPosPrev, mPosPrev, mPos), WeaponsGeometry.PointToSegment(tPos, mPosPrev, mPos)),
                Math.Min(WeaponsGeometry.PointToSegment(mPosPrev, tPosPrev, tPos), WeaponsGeometry.PointToSegment(mPos, tPosPrev, tPos)));
            if (fuseDist < fuseRadius) return true; // the live fuze would fire

            age += dt;
            // Early exit: a coasting missile can never close on a target that is receding
            // faster than the missile's *whole* speed. The closing rate is the missile
            // speed minus the target's radial recede speed; once the radial recede speed
            // reaches v, the gap cannot shrink, however the missile turns. (An earlier
            // test used the raw dot product, which also broke on a crossing target - dot
            // ~ 0, still closing at ~v - and truncated legitimate intercepts.) With no
            // thrust the missile's speed only decays (drag; the gravity term
            // re-accelerates only a diving missile, which the mDir check excludes - such
            // a missile hits the flat ground soon anyway), while the target's speed only
            // grows (the afterburner), so the test is sound. This stops the integration as
            // soon as the outcome is decided instead of burning the 300 s cap: a coasting
            // missile decays from its boost speed to the floor in minutes (drag falls
            // with v^2).
            var radialRecede = Vec3.Dot(tVel, (tPos - mPos).Normalized);
            if (MissileAero.PropellantExhausted(t, age) && radialRecede >= v && mDir.Z >= -0.1)
                break; // the outcome is decided: the fuze can never fire again
            if (MissileAero.PropellantExhausted(t, age) && v < MissileAero.SpeedFloor) break; // out of energy
        }
        return false;
    }

    /// <summary>
    /// A deterministic side beam (horizontal, 90° from the line of sight): the break
    /// destination for a target with no tangential component (a pure radial flyer, e.g. a
    /// tail-chase) - the "left" beam, so the gate is reproducible.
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
    /// the commanded vertical velocity at the current speed) - the wings-level resolution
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

    /// <summary>
    /// Spherical interpolation (the same arc formula the live <c>Steer</c> uses): the
    /// exact direction for a constant turn rate - no chord error, so the coarse gate step
    /// integrates the turn exactly for a steady turn.
    /// </summary>
    private static Vec3 Slerp(Vec3 from, Vec3 to, double t, double angle)
    {
        var sinA = Math.Sin(angle);
        if (sinA < 1e-9) return to;
        return from * (Math.Sin((1.0 - t) * angle) / sinA) + to * (Math.Sin(t * angle) / sinA);
    }
}

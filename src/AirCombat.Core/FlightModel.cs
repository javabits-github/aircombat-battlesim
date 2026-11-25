using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core;

/// <summary>
/// Simplified energy-based flight model. Realistic in behaviour (turns bleed energy,
/// thrust and lift fall off with altitude, damage degrades performance, stall, fuel,
/// wind drift, terrain) but uses lumped coefficients instead of a full 6-DOF model.
///
/// The pilot writes TurnCommand (rad/s), ClimbCommand (m/s), Throttle and Afterburner;
/// the model resolves them against physical limits.
/// </summary>
public static class FlightModel
{
    /// <summary>Standard gravity (m/s²).</summary>
    public const double G = 9.81;
    /// <summary>Standard sea-level air density (kg/m³).</summary>
    public const double SeaLevelDensity = 1.225;

    /// <summary>ISA-ish exponential density falloff, scale height 8.5 km.</summary>
    public static double AirDensity(double altitude, double seaLevelDensity = SeaLevelDensity) =>
        seaLevelDensity * Math.Exp(-Math.Max(0, altitude) / 8500.0);

    /// <summary>
    /// Integrate one physics step.
    /// turnCommand: desired yaw rate rad/s (+ right). climbCommand: desired climb rate m/s.
    /// rollCommand: desired roll rate rad/s (+ right wing down) for roll-based maneuvers.
    /// groundHeight: terrain elevation under the aircraft (meters).
    /// </summary>
    public static void Step(Aircraft a, double turnCommand, double climbCommand, double rollCommand, double dt,
        Weather weather, double groundHeight)
    {
        if (!a.Alive) return;
        // A landed jet is on the ground and retired: no physics (it is still Alive, so it
        // counts as a survivor, but it no longer flies).
        if (a.Landed) return;

        // Remember the pre-step position so swept-path tests (e.g. the missile
        // proximity fuse) can use the aircraft's path this tick, not just its endpoint.
        a.PrevPos = a.Pos;

        var m = a.Model;
        var v = Math.Max(1.0, a.Airspeed);
        var rho = AirDensity(a.Altitude, weather.SeaLevelDensity);
        var densityRatio = rho / SeaLevelDensity;

        // --- Roll: integrate the maneuver roll attitude ---
        // The roll rate is limited by a speed-scaled maximum (a faster airframe can roll
        // faster, up to a hard cap). The attitude is what roll-based maneuvers (barrel
        // rolls, splits, immelmanns) build up; it modulates the climb authority below.
        // When the pilot is not actively rolling, a stability augmentation rights the
        // airframe back to wings level, so a maneuver that ends inverted (a split S) does
        // not leave normal navigation permanently flipped.
        var maxRollRate = Math.Min(5.0, 1.0 + v / 100.0); // rad/s, ~230°/s at 300 m/s
        if (Math.Abs(rollCommand) < 0.05)
        {
            a.RollAttitude = MathUtil.WrapAngle(a.RollAttitude * Math.Exp(-dt * 1.5));
        }
        else
        {
            var rollRate = MathUtil.Clamp(rollCommand, -maxRollRate, maxRollRate);
            a.RollAttitude = MathUtil.WrapAngle(a.RollAttitude + rollRate * dt);
        }
        // When the wings are inverted the lift vector points down, so the commanded climb
        // authority flips sign through the roll: cos is 1 at wings level, 0 at 90° (lift
        // sideways, no vertical authority), -1 at inverted. At RollAttitude = 0 (the
        // common case) this is exactly 1, so existing behaviour is unchanged.
        var rollFactor = Math.Cos(a.RollAttitude);

        // --- Turn: resolve the requested yaw rate against the G limit ---
        // Sustained turn: the G-limited bank. Holding it bleeds energy via induced drag.
        var maxBank = Math.Acos(1.0 / Math.Max(1.01, a.EffectiveMaxG));

        // Instantaneous turn: if the pilot requests a turn faster than the sustained
        // limit and the aircraft has excess energy (afterburner, climb, or speed),
        // allow a deeper transient bank up to a hard G-limit. The induced-drag term
        // below (∝ n²) is what pays for it — an instantaneous turn bleeds hard.
        var requestedBank = Math.Atan2(turnCommand * v, G);
        var hasExcessEnergy = a.Afterburner || a.ClimbRate > 5 || v > m.MaxSpeed * 0.6;
        var hardG = Math.Min(a.EffectiveMaxG * 1.8, 13.0);
        var bankLimit = (Math.Abs(requestedBank) > maxBank && hasExcessEnergy)
            ? Math.Acos(1.0 / Math.Max(1.01, hardG))
            : maxBank;
        var targetBank = MathUtil.Clamp(requestedBank, -bankLimit, bankLimit);
        // A real airframe cannot flip its bank in a single tick, so the actual bank eases
        // toward the requested bank. Two limits shape the easing:
        //  (1) A first-order lag (time constant bankLagTau): the bank closes a fixed
        //      fraction of the *remaining* error each tick. As a low-pass filter it
        //      attenuates the small high-frequency "wag" (a ~1-3° roll that oscillates
        //      back and forth for a stretch) that a bare slew-rate clamp would ring on.
        //  (2) The airframe's roll rate (maxRollRate): a hard cap so a *large* bank change
        //      (reversing a hard turn) still eases at a physical rate instead of snapping
        //      the wings from +80° to -80° in one tick (the original "wing wag").
        // For small bank changes the lag binds (smooth + damped); for large changes the
        // roll-rate cap binds (physical). The yaw rate and load factor below use the
        // *actual* (eased) bank so the turn, drag and lift all respond to the wings as
        // they really are.
        //
        // bankLagTau is a compromise: long enough to damp the wag, short enough that the
        // intentional maneuvers (which share a timescale with it) are barely slowed, so
        // the battle outcome is preserved. (An amplitude-dependent tau was tried and
        // rejected — it damped the fine maneuver adjustments as well as the wag and
        // shifted the outcome far more.)
        const double bankLagTau = 0.15; // s
        var maxBankStep = maxRollRate * dt;
        var bankStep = (targetBank - a.Bank) * (1.0 - Math.Exp(-dt / bankLagTau));
        a.Bank = a.Bank + MathUtil.Clamp(bankStep, -maxBankStep, maxBankStep);
        var bank = a.Bank;
        var yawRate = G * Math.Tan(bank) / v;
        a.Heading = MathUtil.WrapAngle(a.Heading + yawRate * dt);

        // --- Energy: thrust vs drag vs gravity ---
        var n = 1.0 / Math.Cos(bank);
        var q = 0.5 * rho * v * v;
        var cl = (m.Mass * G * n) / Math.Max(1.0, q * m.WingArea);
        // Angle of attack: the required lift coefficient over the lift-curve slope
        // (linear region), capped at the stall angle where the curve saturates.
        a.AngleOfAttack = Math.Min(cl / m.ClAlpha, m.StallAoA);
        // Past stall the lift curve saturates at ClAlpha·StallAoA, so induced drag is
        // computed from the *capped* lift coefficient (L11) — a deep stall doesn't keep
        // growing drag the way the uncapped required-cl would imply.
        var clDrag = Math.Min(cl, m.ClAlpha * m.StallAoA);
        var cd = m.Cd0 * (1.0 + 0.6 * (1.0 - a.Integrity)) + m.KInduced * clDrag * clDrag;
        var drag = q * m.WingArea * cd;
        var thrust = a.EngineOn ? a.EffectiveThrust(a.Afterburner, densityRatio) : 0;
        var gamma = Math.Asin(MathUtil.Clamp(a.ClimbRate / v, -1, 1));
        var dvDt = (thrust - drag) / m.Mass - G * Math.Sin(gamma);

        var newV = v + dvDt * dt;

        // --- Stall: below stall speed the wing cannot hold the load factor ---
        var stall = m.StallSpeed * (1.0 + 0.3 * (1.0 - a.Integrity));
        if (newV < stall)
        {
            newV = Math.Max(stall * 0.92, newV);
            a.ClimbRate = Math.Min(a.ClimbRate, -20);
        }

        // The lower bound can't exceed MaxSpeed (L12): a model with MaxSpeed < 40 would
        // otherwise get a degenerate clamp (min > max).
        newV = MathUtil.Clamp(newV, Math.Min(40, m.MaxSpeed), m.MaxSpeed);

        // --- Climb: limited by excess power and the service ceiling ---
        // All (thrust - drag) power not needed to hold speed goes to climbing:
        // maxClimb = (T - D)·v / (m·g). A hard turn (high induced drag) or thin upper
        // air shrinks this, so turns and climbs compete for the same energy.
        var maxClimb = Math.Max(0.0, (thrust - drag) * v / (m.Mass * G));
        // The commanded climb is in the aircraft frame; the roll factor converts it to the
        // world frame (inverted → a "climb" command descends). The positive bound is the
        // excess-power limit; when inverted the aircraft cannot climb at all, so the
        // positive bound collapses to 0 (it can still dive at the full -200).
        var effectiveClimbCommand = climbCommand * rollFactor;
        var maxPosClimb = rollFactor < 0 ? 0.0 : Math.Min(200, maxClimb);
        var targetClimb = MathUtil.Clamp(effectiveClimbCommand, -200, maxPosClimb);
        if (a.Altitude >= m.MaxAltitude) targetClimb = Math.Min(targetClimb, 0);
        a.ClimbRate += (targetClimb - a.ClimbRate) * Math.Min(1.0, dt * 1.5);

        // Split the new airspeed into horizontal + vertical, preserving flight path angle.
        var sinGamma = MathUtil.Clamp(a.ClimbRate / newV, -1, 1);
        a.ClimbRate = newV * sinGamma;
        a.Speed = newV * Math.Sqrt(1 - sinGamma * sinGamma);

        // --- Integrate position (air motion + wind drift) ---
        var fwd = Vec3.FromHeading(a.Heading);
        a.Pos = a.Pos + fwd * (a.Speed * dt) + new Vec3(0, 0, a.ClimbRate * dt) + weather.WindVector * dt;
        if (a.Pos.Z < groundHeight) a.Pos = new Vec3(a.Pos.X, a.Pos.Y, groundHeight);

        // --- Fuel ---
        if (a.EngineOn)
        {
            var burn = m.FuelBurn * a.Throttle * (a.Afterburner ? 2.2 : 1.0)
                       * (0.55 + 0.45 * densityRatio);
            a.Fuel = Math.Max(0, a.Fuel - burn * dt);
            if (a.Fuel <= 0)
            {
                a.EngineOn = false;
                a.Throttle = 0;
            }
        }

        // --- Ground / terrain impact ---
        // A jet in a controlled landing flare-down (a.Landing) touches down and retires
        // as Landed (still Alive — it made it home, not a loss). Any other terrain
        // contact is a crash: kill on *any* contact, including the slow descent
        // (-5 ≤ ClimbRate < 0) at Speed ≥ 60 that the old gate let slide along the
        // terrain forever as a "zombie" (still alive, still counted in AliveCount).
        if (a.Pos.Z <= groundHeight + 0.5)
        {
            if (a.Landing)
            {
                a.Landed = true;
                a.Landing = false;
                a.ClimbRate = 0;
                a.Speed = 0;
                a.EngineOn = false;
            }
            else
            {
                Destroy(a, "crashed");
            }
        }
    }

    /// <summary>Mark an aircraft destroyed (no longer flying, zero integrity).</summary>
    public static void Destroy(Aircraft a, string cause)
    {
        if (!a.Alive) return;
        a.Alive = false;
        a.Integrity = 0;
    }
}

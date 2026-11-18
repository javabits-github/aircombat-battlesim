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
    public const double G = 9.81;
    public const double SeaLevelDensity = 1.225;

    /// <summary>ISA-ish exponential density falloff, scale height 8.5 km.</summary>
    public static double AirDensity(double altitude, double seaLevelDensity = SeaLevelDensity) =>
        seaLevelDensity * Math.Exp(-Math.Max(0, altitude) / 8500.0);

    /// <summary>
    /// Integrate one physics step.
    /// turnCommand: desired yaw rate rad/s (+ right). climbCommand: desired climb rate m/s.
    /// groundHeight: terrain elevation under the aircraft (meters).
    /// </summary>
    public static void Step(Aircraft a, double turnCommand, double climbCommand, double dt,
        Weather weather, double groundHeight)
    {
        if (!a.Alive) return;

        // Remember the pre-step position so swept-path tests (e.g. the missile
        // proximity fuse) can use the aircraft's path this tick, not just its endpoint.
        a.PrevPos = a.Pos;

        var m = a.Model;
        var v = Math.Max(1.0, a.Airspeed);
        var rho = AirDensity(a.Altitude, weather.SeaLevelDensity);
        var densityRatio = rho / SeaLevelDensity;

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
        var bank = MathUtil.Clamp(requestedBank, -bankLimit, bankLimit);
        a.Bank = bank;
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
        var targetClimb = MathUtil.Clamp(climbCommand, -200, Math.Min(200, maxClimb));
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
        // Kill on *any* terrain contact. A pilot never lands (RTB circles the base),
        // so an aircraft that touches the ground has crashed — including the slow
        // descent (-5 ≤ ClimbRate < 0) at Speed ≥ 60 that the old gate let slide along
        // the terrain forever as a "zombie" (still alive, still counted in AliveCount).
        if (a.Pos.Z <= groundHeight + 0.5)
        {
            Destroy(a, "crashed");
        }
    }

    public static void Destroy(Aircraft a, string cause)
    {
        if (!a.Alive) return;
        a.Alive = false;
        a.Integrity = 0;
    }
}

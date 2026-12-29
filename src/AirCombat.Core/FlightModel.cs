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
///
/// <para><b>Era-appropriate thrust (T4.2a).</b> Jets get constant-N thrust with the
/// √(ρ/ρ_0) turbine falloff; propeller aircraft get the constant-power branch
/// (T = P*η/v, capped at the peak/static thrust). Drag carries a wave-drag rise past
/// the airframe's critical Mach (the shared <see cref="WaveDragFraction"/> shape), and
/// there is no top-speed clamp: a full-throttle airframe settles at its thrust = drag
/// equilibrium, so a prop's speed and a jet's ceiling are physical, not plateaus.</para>
///
/// <para><b>Turn limits (T4.2c).</b> The requested yaw rate resolves against two
/// physical limits. The <i>sustained</i> bank is the G limit further limited by what
/// level flight can hold at this (speed, altitude): the largest load whose induced
/// drag the thrust balances (<see cref="SustainedLoadFactor"/>). Thin air raises that
/// cost (∝ 1/ρ) while thrust falls off, so the sustained turn rate falls with altitude
/// - a prop loses it fast (its P/v thrust is flat in ρ but its induced cost grows),
/// a thrust-rich jet keeps it. The <i>instantaneous</i> bank (beyond the sustained
/// limit, with excess energy) is capped at the hard G-limit <i>and</i> the wing's
/// lift capacity (<see cref="LiftLimit"/>: the AoA limit) - below the corner speed for
/// that load the wing cannot hold it and the turn stalls out. Where neither new limit
/// binds (low AoA: dense air, speed above corner) the bank law is exactly the
/// pre-T4.2c one.</para>
///
/// <para><b>Climb: sustained surplus + zoom funding.</b> The climb command resolves
/// against two bounds: the sustained surplus (all (T - D) power not needed to hold
/// speed) and a zoom-climb bound - kinetic energy converted to altitude, the pull-up
/// a wingover or yo-yo flies - limited per tick so the bleed never drops the airspeed
/// below the stall floor. In a G-limited turn the sustained surplus is ~0 and only the
/// zoom bound carries the climb (the 2026-12-27 wingover finding).</para>
/// </summary>
public static class FlightModel
{
    /// <summary>Standard gravity (m/s^2).</summary>
    public const double G = 9.81;
    /// <summary>Standard sea-level air density (kg/m^3).</summary>
    public const double SeaLevelDensity = 1.225;

    /// <summary>
    /// Propeller efficiency (T4.2a): the peak efficiency of a WWII constant-speed metal
    /// propeller, ~0.85 near its design advance ratio. Lumped: the real curve peaks at
    /// the design point and falls off either side; the 1/v shape of
    /// <see cref="Aircraft.PropThrust"/> captures the high-speed side and the
    /// static-thrust cap the low-speed side.
    /// </summary>
    public const double PropellerEfficiency = 0.85;

    /// <summary>
    /// Afterburner TSFC factor (G3): the afterburner's fuel-consumption penalty over dry
    /// operation (~1.8-2.2x in published figures - the reheat burns fuel to make thrust,
    /// not to make it efficient), applied to the dry <see cref="AircraftModel.Tsfc"/> when
    /// the afterburner is lit. The afterburner thrust itself (MaxThrust vs MilitaryThrust,
    /// ~1.3-1.75x on this roster) already enters through the thrust the factor multiplies;
    /// 1.3 keeps the afterburner's total burn close to the established flat 2.2x at the
    /// typical thrust ratio (~1.7), so the G3 re-model does not silently re-time the
    /// afterburner dashes. Representative figure, no per-type anchor (the roster's types
    /// do not publish per-engine AB TSFC ratios).
    /// </summary>
    public const double AfterburnerTsfcFactor = 1.3;

    /// <summary>ISA-ish exponential density falloff, scale height 8.5 km.</summary>
    public static double AirDensity(double altitude, double seaLevelDensity = SeaLevelDensity) =>
        seaLevelDensity * Math.Exp(-Math.Max(0, altitude) / 8500.0);

    /// <summary>
    /// ISA speed of sound (m/s): 340.3 at sea level, falling with the 0.0065 K/m lapse
    /// rate to the 11 km tropopause, constant above. The shared atmosphere of the
    /// aircraft flight model and the missile energy model (T4.2a moved it here;
    /// <c>MissileKinematics</c> delegates).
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
    /// The wave-drag fraction (T4.2a): the extra drag (as a multiple of <c>Cd0</c>) from
    /// transonic/supersonic wave drag, anchored on the airframe's critical Mach number.
    /// Zero below it, a linear rise through the drag-divergence region to a peak
    /// (+1.0xCd0, 2x total) at critical+0.3, then a decay to the supersonic plateau
    /// (+0.5xCd0, 1.5x total) by critical+1.7, held above - the same shape the missile
    /// energy model uses (T4.1a, with a fixed critical Mach of 0.8). For a WWII prop
    /// (critical ~0.7) the rise sits far outside its envelope, so it costs nothing; for
    /// a jet it is what replaces the old MaxSpeed clamp: the drag rise, not a hard cap,
    /// is what sets the top speed.
    /// </summary>
    public static double WaveDragFraction(double mach, double criticalMach)
    {
        const double riseSpan = 0.3;   // critical Mach -> peak
        const double peak = 1.0;       // +1.0xCd0 at the peak (2x total)
        const double plateau = 0.5;    // the supersonic plateau (1.5x total)
        const double settleSpan = 1.4; // peak -> plateau
        var peakMach = criticalMach + riseSpan;
        if (mach < criticalMach) return 0.0;
        if (mach < peakMach) return peak * (mach - criticalMach) / riseSpan;
        var settleMach = peakMach + settleSpan;
        if (mach < settleMach) return plateau + (peak - plateau) * (settleMach - mach) / settleSpan;
        return plateau;
    }

    /// <summary>
    /// The wing's maximum lift coefficient (T4.2c): the saturated lift curve
    /// (ClAlpha*StallAoA, the same cap <see cref="Step"/> uses for induced drag).
    /// </summary>
    public static double ClMax(AircraftModel m) => m.ClAlpha * m.StallAoA;

    /// <summary>
    /// The maximum load factor the wing can hold at dynamic pressure <paramref name="q"/>
    /// (T4.2c): n = ClMax*q*S/(m*g) - the AoA limit. At or above the corner speed for a
    /// given load the wing holds it; below, the wing cannot produce the load and the turn
    /// is AoA-limited (it stalls out). Thin air lowers q, so this falls with altitude.
    /// The mass is the live state (G3 - mass as state): a jet that has burned fuel has a
    /// higher lift limit at the same q - the wing holds more G on a lighter airframe.
    /// </summary>
    public static double LiftLimit(AircraftModel m, double q, double mass) =>
        ClMax(m) * q * m.WingArea / (mass * G);

    /// <summary>
    /// The maximum <i>sustained</i> load factor (T4.2c): the largest n such that level
    /// flight balances thrust = drag at that load. Induced drag at load n is
    /// k*(mgn)^2/(qS), so T = D0 + k*(mg)^2n^2/(qS) -> n = √(max(0, T-D0)*qS/(k*(mg)^2)),
    /// capped by the G limit and the lift limit, and floored at 1g. Thin air raises the
    /// induced cost of a given bank (∝ 1/ρ) while thrust falls off (√ρ for a jet; the
    /// prop's P/v is flatter), so the sustained turn rate falls with altitude. The 1g
    /// floor: an airframe above its thrust = drag equilibrium is already bleeding in
    /// straight flight, so there the sustained limit stays the wings-level law (the
    /// low-AoA regime the pre-T4.2c bank law defines). The mass is the live state (G3):
    /// a lighter airframe holds a higher sustained G at the same thrust - the bingo-fuel
    /// jet out-turns the full-fuel one.
    /// </summary>
    public static double SustainedLoadFactor(Aircraft a, double q, double thrust, double drag0)
    {
        var m = a.Model;
        var mass = a.Mass;
        var lift = LiftLimit(m, q, mass);
        var n = Math.Sqrt(Math.Max(0.0, thrust - drag0) * q * m.WingArea
            / (m.KInduced * mass * G * mass * G));
        return Math.Min(a.EffectiveMaxG, Math.Max(1.0, Math.Min(n, lift)));
    }

    /// <summary>
    /// The parasitic drag in newtons at dynamic pressure <paramref name="q"/> (T4.2c):
    /// Cd0 with the damage degradation and the wave-drag rise - the same shape
    /// <see cref="Step"/> integrates, factored out so the sustained-turn limit and the
    /// pilot-facing turn rates share one definition. <paramref name="storeCdA"/> is the
    /// drag area (m^2) of the stores still on the rack (G3 - stores drag): each added as a
    /// pure area term, so a loaded jet pays for its racks in the sustained-turn limit too,
    /// not just in the live integration.
    /// </summary>
    public static double ParasiticDrag(AircraftModel m, double q, double integrity, double mach, double storeCdA = 0.0) =>
        m.Cd0 * (1.0 + 0.6 * (1.0 - integrity)) * (1.0 + WaveDragFraction(mach, m.CriticalMach)) * q * m.WingArea + storeCdA * q;

    /// <summary>
    /// The climb authority at wings-level (n = 1) (F3): <c>(T - D)/(m*g)</c> - the sine of
    /// the steepest sustained climb the airframe can hold at its current (speed, altitude)
    /// on the given throttle setting. The same energy balance <see cref="Step"/> integrates,
    /// bit-exact: thrust at the given throttle (military power, no afterburner - the engine,
    /// damage and icing factors the integration applies, on the live mass), parasitic drag
    /// with the wave-drag rise and the stores' drag area, induced drag at wings-level. A
    /// value of 0.10 is a sustained climb of ~6°; at or below zero the airframe flies a
    /// flat glide at that setting - it cannot climb there at all.
    /// <para>The decision-side gate for the energy-climb selections: the yo-yo family's
    /// up-leg flies 0.5 throttle, no afterburner (the <c>YoYo</c> law), so the pilot asks
    /// this at that setting before selecting HighYoYo / HighYoYoDefense / Pitchback - it
    /// does not pick a climb it cannot physically hold (the stub pathology: a flat glide
    /// that bleeds the speed the maneuver exists to manage).</para>
    /// </summary>
    public static double ClimbAuthority(Aircraft a, double throttle, Weather weather)
    {
        var m = a.Model;
        var v = Math.Max(1.0, a.Airspeed);
        var rho = AirDensity(a.Altitude, weather.SeaLevelDensity);
        var densityRatio = rho / SeaLevelDensity;
        var q = 0.5 * rho * v * v;
        var mach = v / SpeedOfSound(a.Altitude);
        var thrust = a.EngineOn ? a.FullPowerThrust(false, densityRatio, v) * throttle * weather.IcingFactor : 0.0;
        // Wings-level (n = 1), the same lift/induced-drag shape Step integrates (L11:
        // the induced drag is computed from the *capped* lift coefficient).
        var clDrag = Math.Min((a.Mass * G) / Math.Max(1.0, q * m.WingArea), ClMax(m));
        var cd = m.Cd0 * (1.0 + 0.6 * (1.0 - a.Integrity)) * (1.0 + WaveDragFraction(mach, m.CriticalMach))
               + m.KInduced * clDrag * clDrag;
        var drag = q * m.WingArea * cd + a.Loadout.StoreDragArea * q;
        return (thrust - drag) / (a.Mass * G);
    }

    /// <summary>
    /// The military-power throttle (0-1) that <i>sustains</i> a level turn at the given
    /// rate at the aircraft's current speed and altitude - the exact inverse of
    /// <see cref="SustainedLoadFactor"/>'s thrust balance (T4.2c). A level turn at rate ω
    /// resolves to bank atan(ωv/g), i.e. load n = √(1+(ωv/g)^2) - the same identity the
    /// turn law uses (yawRate = g*tan(bank)/v) - and the thrust that balances drag at
    /// that load is T = D0 + k*(mg)^2*n^2/(qS) (parasitic with the wave-drag rise and the
    /// stores' drag area, induced at load n, on the live mass). The throttle is that
    /// thrust over the airframe's full-power thrust - <see cref="Aircraft.FullPowerThrust"/>
    /// with the same √ρ, damage, engine and icing factors the integration applies - so it
    /// inverts correctly for jets and props alike. The available side must be full power:
    /// dividing by a throttle-scaled available is self-referential, and the floor
    /// ratchets (a low current throttle inflates it, it pins the throttle, and the
    /// braking curve never decelerates). At the
    /// returned setting the sustained limit equals the required load exactly: the turn is
    /// sustainable, not merely requested. Clamped to [0, 1] - a demanded throttle past
    /// full power means the airframe cannot hold the rate (the caller gets its best
    /// effort); a dead engine (zero available thrust) also returns 1, the full demand.
    /// Formation laws use it to keep the bank alive while they close or hold station
    /// (K1's refueling approach flies the tanker's track turn with it).
    /// </summary>
    public static double ThrottleForSustainedTurn(Aircraft a, double turnRate, Weather weather)
    {
        var v = Math.Max(1.0, a.Airspeed);
        var rho = AirDensity(a.Altitude, weather.SeaLevelDensity);
        var densityRatio = rho / SeaLevelDensity;
        var q = 0.5 * rho * v * v;
        var mach = v / SpeedOfSound(a.Altitude);
        var m = a.Model;
        var wv = turnRate * v / G;
        var n = Math.Sqrt(1.0 + wv * wv); // the level-turn load at this rate (1/cos of the resolved bank)
        var drag0 = ParasiticDrag(m, q, a.Integrity, mach, a.Loadout.StoreDragArea);
        var required = drag0 + m.KInduced * (a.Mass * G) * (a.Mass * G) * n * n / (q * m.WingArea);
        var available = a.FullPowerThrust(false, densityRatio, v) * weather.IcingFactor;
        return available <= 0.0 ? 1.0 : MathUtil.Clamp(required / available, 0.0, 1.0);
    }

    /// <summary>
    /// Integrate one physics step.
    /// turnCommand: desired yaw rate rad/s (+ right). climbCommand: desired climb rate m/s.
    /// rollCommand: desired roll rate rad/s (+ right wing down) for roll-based maneuvers.
    /// groundHeight: terrain elevation under the aircraft (meters).
    /// </summary>
    public static void Step(Aircraft a, double turnCommand, double climbCommand, double rollCommand, double dt,
        Weather weather, double groundHeight)
    {
        if (!a.Alive || a.Landed)
        {
            // A landed jet is retired but still Alive. Do not leave a stale swept path
            // from its last flight step: geometry falls back to the current pose when
            // the complete previous state is invalid.
            a.PrevPos = a.Pos;
            a.PrevHeading = a.Heading;
            a.PrevPitch = a.Pitch;
            a.PrevRoll = a.Roll;
            a.PrevStateValid = false;
            return;
        }

        // Remember the pre-step position and attitude so swept-path tests (e.g. the
        // missile proximity fuse) can use the aircraft's path and rotation this tick,
        // not just its endpoint.
        a.PrevPos = a.Pos;
        a.PrevHeading = a.Heading;
        a.PrevPitch = a.Pitch;
        a.PrevRoll = a.Roll;
        a.PrevStateValid = true;

        var m = a.Model;
        var v = Math.Max(1.0, a.Airspeed);
        var rho = AirDensity(a.Altitude, weather.SeaLevelDensity);
        var densityRatio = rho / SeaLevelDensity;
        // Shared by the turn limits below and the energy model (T4.2c).
        var q = 0.5 * rho * v * v;
        var mach = v / SpeedOfSound(a.Altitude);
        // H2: airframe icing cuts thrust (IcingFactor - a minimal continuous model). It is
        // exactly 1.0 in warm or dry air, and x * 1.0 is bit-for-bit x, so Clear weather's
        // thrust is unchanged.
        var thrust = a.EngineOn ? a.EffectiveThrust(a.Afterburner, densityRatio, v) * weather.IcingFactor : 0;

        // --- Roll: integrate the maneuver roll attitude ---
        // The roll rate is limited by a speed-scaled maximum (a faster airframe can roll
        // faster, up to a hard cap). The attitude is what roll-based maneuvers (barrel
        // rolls, splits, immelmanns) build up; it modulates the climb authority below.
        // When the pilot is not actively rolling, a stability augmentation rights the
        // airframe back to wings level, so a maneuver that ends inverted (a split S) does
        // not leave normal navigation permanently flipped.
        var damageFactor = a.DamageManeuverFactor;
        // The roll rate and the bank-response lag both ride the airframe's damage factor
        // (structural + flight controls): a damaged jet rolls and changes bank much more
        // sluggishly, so it cannot snap its wings into a defensive break as quickly.
        var maxRollRate = Math.Min(5.0, 1.0 + v / 100.0) * damageFactor; // rad/s, ~230°/s at 300 m/s pristine
        if (Math.Abs(rollCommand) < 0.05)
        {
            // Stability augmentation rights the attitude; it does not unwind the cumulative
            // roll flown, so a completed 360° roll stays completed for the exit check.
            a.RollAttitude = MathUtil.WrapAngle(a.RollAttitude * Math.Exp(-dt * 1.5));
        }
        else
        {
            var rollRate = MathUtil.Clamp(rollCommand, -maxRollRate, maxRollRate);
            var delta = rollRate * dt;
            a.RollAttitude = MathUtil.WrapAngle(a.RollAttitude + delta);
            a.RollAccum += delta;
        }
        // When the wings are inverted the lift vector points down, so the commanded climb
        // authority flips sign through the roll: cos is 1 at wings level, 0 at 90° (lift
        // sideways, no vertical authority), -1 at inverted. At RollAttitude = 0 (the
        // common case) this is exactly 1, so existing behaviour is unchanged.
        var rollFactor = Math.Cos(a.RollAttitude);

        // --- Turn: resolve the requested yaw rate against the limits (T4.2c) ---
        // (S) Sustained turn: the G-limited bank, further limited by what level flight
        // can hold at this (speed, altitude) - the largest load whose induced drag the
        // thrust balances. Thin air raises that cost (∝ 1/ρ) while thrust falls off
        // (√ρ for a jet), so the sustained bank - and with it the turn rate - falls
        // with altitude. Floored at 1g (see SustainedLoadFactor): an airframe above
        // its thrust = drag equilibrium is already bleeding in straight flight, so
        // there the pre-T4.2c G law stays the low-AoA regime, unchanged.
        var storeCdA = a.Loadout.StoreDragArea;
        var drag0 = ParasiticDrag(m, q, a.Integrity, mach, storeCdA);
        var nSust = SustainedLoadFactor(a, q, thrust, drag0);
        var maxBank = Math.Acos(1.0 / Math.Max(1.01, nSust));

        // (I) Instantaneous turn: if the pilot requests a turn faster than the sustained
        // limit and the aircraft has excess energy (afterburner, climb, or speed),
        // allow a deeper transient bank up to the hard G-limit - and no further than
        // the wing's lift capacity (the AoA limit): below the corner speed for that
        // load the wing cannot hold it, so the turn stalls out. The induced-drag term
        // below (∝ n^2) is what pays for it - an instantaneous turn bleeds hard.
        var requestedBank = Math.Atan2(turnCommand * v, G);
        var hasExcessEnergy = a.Afterburner || a.ClimbRate > 5 || v > m.MaxSpeed * 0.6;
        var hardG = a.HardMaxG;
        var nInst = Math.Min(hardG, LiftLimit(m, q, a.Mass));
        var bankLimit = (Math.Abs(requestedBank) > maxBank && hasExcessEnergy)
            ? Math.Acos(1.0 / Math.Max(1.01, nInst))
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
        // rejected - it damped the fine maneuver adjustments as well as the wag and
        // shifted the outcome far more.)
        // The bank-response lag also stretches under damage (inverse of the damage
        // factor, floored at 0.25 so it cannot blow up): a wounded jet's wings respond
        // more slowly to every bank command, not just the large roll-rate-capped ones.
        var bankLagTau = 0.15 / Math.Clamp(damageFactor, 0.25, 1.0); // s
        var maxBankStep = maxRollRate * dt;
        var bankStep = (targetBank - a.Bank) * (1.0 - Math.Exp(-dt / bankLagTau));
        a.Bank = a.Bank + MathUtil.Clamp(bankStep, -maxBankStep, maxBankStep);
        var bank = a.Bank;
        var yawRate = G * Math.Tan(bank) / v;
        a.Heading = MathUtil.WrapAngle(a.Heading + yawRate * dt);

        // --- Energy: thrust vs drag vs gravity --- (q, mach and thrust are computed
        // above, shared with the turn limits). The lift the wing must produce weighs the
        // *live* mass (G3 - mass as state): a jet that has burned fuel pulls less Cl.
        var n = 1.0 / Math.Cos(bank);
        var cl = (a.Mass * G * n) / Math.Max(1.0, q * m.WingArea);
        // Angle of attack: the required lift coefficient over the lift-curve slope
        // (linear region), capped at the stall angle where the curve saturates.
        a.AngleOfAttack = Math.Min(cl / m.ClAlpha, m.StallAoA);
        // Past stall the lift curve saturates at ClAlpha*StallAoA, so induced drag is
        // computed from the *capped* lift coefficient (L11) - a deep stall doesn't keep
        // growing drag the way the uncapped required-cl would imply.
        var clDrag = Math.Min(cl, m.ClAlpha * m.StallAoA);
        // Wave drag (T4.2a): past the airframe's critical Mach the drag-divergence rise
        // multiplies the parasitic term (the shared shape, anchored on CriticalMach).
        var cd = m.Cd0 * (1.0 + 0.6 * (1.0 - a.Integrity)) * (1.0 + WaveDragFraction(mach, m.CriticalMach))
               + m.KInduced * clDrag * clDrag;
        // Stores on the rack add a pure drag-area term (G3 - stores drag), outside the
        // airframe's Cd: each store is a fixed m^2 of frontal area, not a multiplier.
        var drag = q * m.WingArea * cd + storeCdA * q;
        var gamma = Math.Asin(MathUtil.Clamp(a.ClimbRate / v, -1, 1));
        var dvDt = (thrust - drag) / a.Mass - G * Math.Sin(gamma);

        var newV = v + dvDt * dt;

        // --- Stall: below stall speed the wing cannot hold the load factor ---
        var stall = m.StallSpeed * (1.0 + 0.3 * (1.0 - a.Integrity));
        if (newV < stall)
        {
            newV = Math.Max(stall * 0.92, newV);
            a.ClimbRate = Math.Min(a.ClimbRate, -20);
        }

        // Speed floor only (T4.2a): there is no upper bound. The top speed emerges from
        // thrust = drag - a prop's P/v curve and the wave-drag rise both fall off, so a
        // full-throttle airframe settles at its equilibrium speed instead of plateauing
        // at a clamp (the old MaxSpeed cap made every envelope a flat line). The floor
        // is a stall safety net (40 m/s, or MaxSpeed when that is lower).
        newV = Math.Max(newV, Math.Min(40, m.MaxSpeed));

        // --- Climb: sustained surplus + zoom-climb funding (KE -> PE) ---
        // The sustained bound: all (thrust - drag) power not needed to hold speed goes
        // to climbing, maxClimb = (T - D)*v / (m*g). A hard turn (high induced drag) or
        // thin upper air shrinks this, so turns and climbs compete for the same energy -
        // in a G-limited turn the surplus collapses and the sustained climb is ~0.
        //
        // The zoom bound (the 2026-12-27 wingover finding): a real airframe also climbs
        // by converting kinetic energy - the pull-up of a wingover, immelmann or yo-yo
        // funds climbs beyond the sustained surplus from the speed it bleeds. The bound
        // is the per-tick energy the velocity update can pay without dropping below the
        // stall floor: C <= v*[(T - D)/m + (v - stall)/dt] / g. The integration below
        // already charges the climb its gravity cost (dvDt -= g*sin(gamma)), so the
        // funding is exact, not a gift; as the reserve runs out (v -> stall) the bound
        // collapses to the sustained term and the stall guard ends the zoom.
        var maxClimb = Math.Max(0.0, (thrust - drag) * v / (a.Mass * G));
        var zoomClimb = v * ((thrust - drag) / a.Mass + (v - stall) / dt) / G;
        // The commanded climb is in the aircraft frame; the roll factor converts it to the
        // world frame (inverted -> a "climb" command descends). The positive bound is the
        // sustained/zoom limit; when inverted the aircraft cannot climb at all, so the
        // positive bound collapses to 0 (it can still dive at the full -200).
        var effectiveClimbCommand = climbCommand * rollFactor;
        var maxPosClimb = rollFactor < 0 ? 0.0 : Math.Min(200, Math.Max(maxClimb, zoomClimb));
        var targetClimb = MathUtil.Clamp(effectiveClimbCommand, -200, maxPosClimb);
        if (a.Altitude >= m.MaxAltitude) targetClimb = Math.Min(targetClimb, 0);
        a.ClimbRate += (targetClimb - a.ClimbRate) * Math.Min(1.0, dt * 1.5);

        // Split the new airspeed into horizontal + vertical, preserving flight path angle.
        var sinGamma = MathUtil.Clamp(a.ClimbRate / newV, -1, 1);
        a.ClimbRate = newV * sinGamma;
        a.Speed = newV * Math.Sqrt(1 - sinGamma * sinGamma);

        // --- Integrate position (air motion + wind drift) ---
        // H2: the turbulent gust rides the drift - the fluctuating air-mass motion the jet is
        // advected with. Zero in calm air (Clear weather's snapshot carries no gust), so the
        // sum is bit-for-bit the historical wind drift there.
        var fwd = Vec3.FromHeading(a.Heading);
        a.Pos = a.Pos + fwd * (a.Speed * dt) + new Vec3(0, 0, a.ClimbRate * dt)
            + (weather.WindVector + weather.TurbulenceGust) * dt;
        if (a.Pos.Z < groundHeight) a.Pos = new Vec3(a.Pos.X, a.Pos.Y, groundHeight);

        // --- Fuel (G3 - TSFC burn, mass as state) ---
        // Burn is thrust-driven: kg/s = TSFC x thrust. Each airframe's Tsfc is
        // calibrated on the established flat fuelBurn rate - the reference condition
        // (full throttle at military power, sea level; props: full shaft power) burns
        // exactly the old rate, so battle pacing is preserved while the *shape* becomes
        // physical. Jets ride the live EffectiveThrust, so burn already tracks throttle,
        // the √ρ altitude falloff, damage and the afterburner; the AB adds the
        // AfterburnerTsfcFactor on top (reheat makes thrust, not efficiency). Props burn
        // shaft power x throttle with no altitude factor - a supercharged engine holds
        // its rated power (a deliberate divergence from the old blanket 0.55+0.45ρr).
        // The burn leaves the airframe: Mass is derived from Fuel (Aircraft.Mass), so
        // a bingo-fuel jet out-turns the full-fuel one - fuel is weight, not a timer.
        if (a.EngineOn)
        {
            var burn = m.Propeller
                ? m.Tsfc * m.PropPower * a.Throttle / 3600.0
                : m.Tsfc * thrust / (G * 3600.0) * (a.Afterburner ? AfterburnerTsfcFactor : 1.0);
            a.Fuel = Math.Max(0, a.Fuel - burn * dt);
            if (a.Fuel <= 0)
            {
                a.EngineOn = false;
                a.Throttle = 0;
            }
        }

        // --- Ground / terrain impact ---
        // A jet in a controlled landing flare-down (a.Landing) touches down and retires
        // as Landed (still Alive - it made it home, not a loss). Any other terrain
        // contact is a crash: kill on *any* contact, including the slow descent
        // (-5 <= ClimbRate < 0) at Speed >= 60 that the old gate let slide along the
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

        // A touchdown or crash retires the airframe during this step. Do not leave the
        // pre-step swept state available to the weapon geometry for a landed (still alive)
        // aircraft; the next geometry read falls back to its current pose.
        if (a.Landed || !a.Alive)
        {
            a.PrevPos = a.Pos;
            a.PrevHeading = a.Heading;
            a.PrevPitch = a.Pitch;
            a.PrevRoll = a.Roll;
            a.PrevStateValid = false;
        }
    }

    /// <summary>
    /// Mark an aircraft destroyed (no longer flying, zero integrity). The subsystems
    /// (I1) are zeroed with it: a destroyed airframe has no working systems - the
    /// functional state stays consistent with the structural one for any reader
    /// (the log, the exporter, the tests).
    /// </summary>
    public static void Destroy(Aircraft a, string cause)
    {
        if (!a.Alive) return;
        a.Alive = false;
        a.Integrity = 0;
        a.Subsystems.Zero();
    }
}
